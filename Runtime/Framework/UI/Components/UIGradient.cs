using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace AlloyFramework.UI
{
    /// <summary>
    /// 基于 UGUI 顶点色的轻量渐变网格效果组件，支持水平、垂直、任意角度、菱形与径向渐变，
    /// 不引入额外材质、不打断 Canvas 合批。
    /// </summary>
    public class UIGradient : BaseMeshEffect
    {
        private const float EPSILON = 0.0001f; // 浮点数除零与边界比较容差。
        private const int RADIALSTEPS = 64; // 径向渐变重建圆面的边缘顶点数。

        private static readonly float[] m_trianglePositions = new float[3]; // 单三角形三顶点的轴向坐标复用缓存。
        private static readonly List<float> m_gradientStops = new List<float>(); // 渐变停靠点坐标复用缓存。

        [SerializeField]
        private EGradientType m_gradientType = EGradientType.Horizontal; // 渐变方向与几何类型。

        [SerializeField]
        private EGradientBlendMode m_blendMode = EGradientBlendMode.Multiply; // 渐变色与原顶点色的混合模式。

        [SerializeField]
        [Tooltip("启用后在多色标位置切分三角形以精确呈现多段渐变；网格已很复杂（如文本）时可关闭。")]
        private bool m_modifyVertices = true; // 是否按色标停靠点细分三角形网格。

        [SerializeField]
        [Range(-1f, 1f)]
        private float m_offset; // 渐变沿主轴的归一化偏移量。

        [SerializeField]
        private float m_xOffset; // 水平斜切偏移量（按 UV.y 对顶底边施加反向位移）。

        [SerializeField]
        [Range(0.1f, 10f)]
        private float m_zoom = 1f; // 渐变采样缩放倍率。

        [SerializeField]
        [Range(-180f, 180f)]
        [Header("仅在 GradientType 为 Angle 时生效")]
        private float m_angle = 45f; // 任意角度渐变的方向角（单位：度）。

        [SerializeField]
        private bool m_blendBaseColor; // 混合时是否以 Graphic.color 替代原始顶点色作为底色。

        [SerializeField]
        private Gradient m_effectGradient = CreateDefaultGradient(); // 用于采样的渐变色带。

        private readonly List<UIVertex> m_vertexList = new List<UIVertex>(); // 原始网格顶点流复用缓存。
        private readonly List<int> m_originIndices = new List<int>(3); // 三角形切分时的起始顶点索引缓存。
        private readonly List<UIVertex> m_starts = new List<UIVertex>(3); // 三角形切分时的起始顶点缓存。
        private readonly List<UIVertex> m_ends = new List<UIVertex>(2); // 三角形切分时的切点顶点缓存。

        /// <summary>渐变方向与几何类型。</summary>
        public enum EGradientType
        {
            /// <summary>水平从左到右渐变。</summary>
            Horizontal,

            /// <summary>垂直从下到上渐变。</summary>
            Vertical,

            /// <summary>从中心向四周的径向渐变（开启 ModifyVertices 时不适用于九宫格）。</summary>
            Radial,

            /// <summary>从中心向四周的菱形渐变（开启 ModifyVertices 时不适用于九宫格）。</summary>
            Diamond,

            /// <summary>按指定角度方向进行的线性渐变。</summary>
            Angle
        }

        /// <summary>渐变颜色与原顶点色的混合方式。</summary>
        public enum EGradientBlendMode
        {
            /// <summary>直接覆盖原顶点色。</summary>
            Override,

            /// <summary>与原顶点色相加。</summary>
            Add,

            /// <summary>与原顶点色相乘。</summary>
            Multiply
        }

        /// <summary>获取或设置渐变色与原顶点色的混合模式。</summary>
        public virtual EGradientBlendMode BlendMode
        {
            get => m_blendMode;
            set
            {
                m_blendMode = value;
                MarkVerticesDirty();
            }
        }

        /// <summary>获取或设置渐变色带。</summary>
        public virtual Gradient EffectGradient
        {
            get => m_effectGradient;
            set
            {
                m_effectGradient = value ?? CreateDefaultGradient();
                MarkVerticesDirty();
            }
        }

        /// <summary>获取或设置渐变的颜色关键帧数组。</summary>
        public virtual GradientColorKey[] ColorKeys
        {
            get => m_effectGradient.colorKeys;
            set
            {
                if (value == null)
                {
                    return;
                }

                m_effectGradient.colorKeys = value;
                MarkVerticesDirty();
            }
        }

        /// <summary>获取或设置渐变的透明度关键帧数组。</summary>
        public virtual GradientAlphaKey[] AlphaKeys
        {
            get => m_effectGradient.alphaKeys;
            set
            {
                if (value == null)
                {
                    return;
                }

                m_effectGradient.alphaKeys = value;
                MarkVerticesDirty();
            }
        }

        /// <summary>获取或设置渐变方向与几何类型。</summary>
        public virtual EGradientType GradientType
        {
            get => m_gradientType;
            set
            {
                m_gradientType = value;
                MarkVerticesDirty();
            }
        }

        /// <summary>获取或设置是否按多色标位置切分三角形网格。</summary>
        public virtual bool ModifyVertices
        {
            get => m_modifyVertices;
            set
            {
                m_modifyVertices = value;
                MarkVerticesDirty();
            }
        }

        /// <summary>获取或设置渐变的归一化偏移量。</summary>
        public virtual float Offset
        {
            get => m_offset;
            set
            {
                m_offset = value;
                MarkVerticesDirty();
            }
        }

        /// <summary>获取或设置渐变缩放倍率。</summary>
        public virtual float Zoom
        {
            get => m_zoom;
            set
            {
                m_zoom = Mathf.Max(0.01f, value);
                MarkVerticesDirty();
            }
        }

        /// <summary>获取或设置任意角度渐变的方向角（单位：度）。</summary>
        public virtual float Angle
        {
            get => m_angle;
            set
            {
                m_angle = value;
                MarkVerticesDirty();
            }
        }

        /// <summary>获取或设置混合时是否以 Graphic.color 作为基础底色。</summary>
        public bool BlendBaseColor
        {
            get => m_blendBaseColor;
            set
            {
                m_blendBaseColor = value;
                MarkVerticesDirty();
            }
        }

        /// <summary>获取当前水平斜切偏移量。</summary>
        public float XOffset => m_xOffset;

        /// <summary>
        /// 设置水平斜切偏移量并触发网格顶点刷新。
        /// </summary>
        /// <param name="xOffset">水平斜切像素偏移量。</param>
        public void SetXOffset(float xOffset)
        {
            m_xOffset = xOffset;
            MarkVerticesDirty();
        }

        /// <summary>
        /// 便捷设置双色线性渐变（0 处为起点色，1 处为终点色）并立即刷新顶点。
        /// </summary>
        /// <param name="startColor">渐变起点颜色。</param>
        /// <param name="endColor">渐变终点颜色。</param>
        public void SetTwoColorGradient(Color startColor, Color endColor)
        {
            if (m_effectGradient == null)
            {
                m_effectGradient = new Gradient();
            }

            GradientColorKey[] colorKeys =
            {
                new GradientColorKey(startColor, 0f),
                new GradientColorKey(endColor, 1f)
            };
            GradientAlphaKey[] alphaKeys =
            {
                new GradientAlphaKey(startColor.a, 0f),
                new GradientAlphaKey(endColor.a, 1f)
            };
            m_effectGradient.SetKeys(colorKeys, alphaKeys);
            MarkVerticesDirty();
        }

        /// <summary>
        /// 修改 UGUI 顶点流以应用当前配置的顶点色渐变效果。
        /// </summary>
        /// <param name="helper">UGUI 网格顶点辅助器。</param>
        public override void ModifyMesh(VertexHelper helper)
        {
            if (!IsActive() || helper == null || helper.currentVertCount == 0)
            {
                return;
            }

            if (m_effectGradient == null)
            {
                m_effectGradient = CreateDefaultGradient();
            }

            m_vertexList.Clear();
            helper.GetUIVertexStream(m_vertexList);
            if (m_vertexList.Count == 0)
            {
                return;
            }

            switch (m_gradientType)
            {
                case EGradientType.Horizontal:
                case EGradientType.Vertical:
                    ApplyLinearGradient(helper);
                    break;
                case EGradientType.Angle:
                    ApplyAngleGradient(helper);
                    break;
                case EGradientType.Diamond:
                    ApplyDiamondGradient(helper);
                    break;
                case EGradientType.Radial:
                    ApplyRadialGradient(helper);
                    break;
            }
        }

        private void ApplyLinearGradient(VertexHelper helper)
        {
            Rect bounds = GetBounds(m_vertexList);
            bool isVertical = m_gradientType == EGradientType.Vertical;
            float min = isVertical ? bounds.yMin : bounds.xMin;
            float span = isVertical ? bounds.height : bounds.width;
            float safeZoom = Mathf.Max(0.01f, m_zoom);
            if (span <= EPSILON)
            {
                return;
            }

            float invScaledSpan = 1f / span / safeZoom;
            float zoomOffset = (1f - (1f / safeZoom)) * 0.5f;
            float effectiveOffset = (m_offset * (1f - zoomOffset)) - zoomOffset;

            if (m_modifyVertices)
            {
                SplitTrianglesAtGradientStops(m_vertexList, bounds, zoomOffset, helper);
            }

            UIVertex vertex = default;
            int vertCount = helper.currentVertCount;
            for (int index = 0; index < vertCount; index++)
            {
                helper.PopulateUIVertex(ref vertex, index);
                float axisPos = isVertical ? vertex.position.y : vertex.position.x;
                float t = Mathf.Clamp01((axisPos - min) * invScaledSpan - effectiveOffset);
                vertex.color = BlendColor(vertex.color, m_effectGradient.Evaluate(t));

                // 可选斜切：根据 UV.y 对顶底边施加反向水平位移。
                if (Mathf.Abs(m_xOffset) > EPSILON)
                {
                    if (Mathf.Abs(vertex.uv0.y) <= EPSILON)
                    {
                        vertex.position = new Vector3(
                            vertex.position.x - m_xOffset * (vertex.uv0.x / 0.5f),
                            vertex.position.y,
                            vertex.position.z);
                    }
                    else if (Mathf.Abs(vertex.uv0.y - 1f) <= EPSILON)
                    {
                        vertex.position = new Vector3(
                            vertex.position.x + m_xOffset * ((1f - vertex.uv0.x) / 0.5f),
                            vertex.position.y,
                            vertex.position.z);
                    }
                }

                helper.SetUIVertex(vertex, index);
            }
        }

        private void ApplyAngleGradient(VertexHelper helper)
        {
            float radians = m_angle * Mathf.Deg2Rad;
            Vector2 direction = new Vector2(Mathf.Cos(radians), Mathf.Sin(radians));
            float safeZoom = Mathf.Max(0.01f, m_zoom);

            // 按所有顶点沿角度方向的实际投影极值归一化，确保 -180°~180° 全角度完整铺满色带。
            float minProj = float.MaxValue;
            float maxProj = float.MinValue;
            int vertCount = helper.currentVertCount;
            UIVertex vertex = default;
            for (int index = 0; index < vertCount; index++)
            {
                helper.PopulateUIVertex(ref vertex, index);
                float proj = vertex.position.x * direction.x + vertex.position.y * direction.y;
                if (proj < minProj)
                {
                    minProj = proj;
                }

                if (proj > maxProj)
                {
                    maxProj = proj;
                }
            }

            float projSpan = maxProj - minProj;
            if (projSpan <= EPSILON)
            {
                return;
            }

            float invScaledSpan = 1f / projSpan / safeZoom;
            float zoomOffset = (1f - (1f / safeZoom)) * 0.5f;
            float effectiveOffset = (m_offset * (1f - zoomOffset)) - zoomOffset;

            for (int index = 0; index < vertCount; index++)
            {
                helper.PopulateUIVertex(ref vertex, index);
                float proj = vertex.position.x * direction.x + vertex.position.y * direction.y;
                float t = Mathf.Clamp01((proj - minProj) * invScaledSpan - effectiveOffset);
                vertex.color = BlendColor(vertex.color, m_effectGradient.Evaluate(t));
                helper.SetUIVertex(vertex, index);
            }
        }

        private void ApplyDiamondGradient(VertexHelper helper)
        {
            Rect bounds = GetBounds(m_vertexList);
            float safeZoom = Mathf.Max(0.01f, m_zoom);
            if (bounds.height <= EPSILON)
            {
                return;
            }

            float invHeight = 1f / bounds.height / safeZoom;
            Vector3 center = new Vector3(bounds.center.x, bounds.center.y, m_vertexList[0].position.z);
            int vertexCount = m_vertexList.Count;

            if (m_modifyVertices)
            {
                helper.Clear();
                for (int index = 0; index < vertexCount; index++)
                {
                    helper.AddVert(m_vertexList[index]);
                }

                UIVertex centralVertex = new UIVertex
                {
                    position = center,
                    normal = m_vertexList[0].normal,
                    uv0 = new Vector2(0.5f, 0.5f),
                    color = Color.white
                };
                helper.AddVert(centralVertex);

                for (int index = 1; index < vertexCount; index++)
                {
                    helper.AddTriangle(index - 1, index, vertexCount);
                }

                helper.AddTriangle(0, vertexCount - 1, vertexCount);
            }

            UIVertex vertex = default;
            int totalVerts = helper.currentVertCount;
            for (int index = 0; index < totalVerts; index++)
            {
                helper.PopulateUIVertex(ref vertex, index);
                float t = Mathf.Clamp01(Vector3.Distance(vertex.position, center) * invHeight - m_offset);
                vertex.color = BlendColor(vertex.color, m_effectGradient.Evaluate(t));
                helper.SetUIVertex(vertex, index);
            }
        }

        private void ApplyRadialGradient(VertexHelper helper)
        {
            Rect bounds = GetBounds(m_vertexList);
            float safeZoom = Mathf.Max(0.01f, m_zoom);
            if (bounds.width <= EPSILON || bounds.height <= EPSILON)
            {
                return;
            }

            float invWidth = 1f / bounds.width / safeZoom;
            float invHeight = 1f / bounds.height / safeZoom;

            if (m_modifyVertices)
            {
                helper.Clear();

                float radiusX = bounds.width * 0.5f;
                float radiusY = bounds.height * 0.5f;
                float baseZ = m_vertexList[0].position.z;
                Vector3 baseNormal = m_vertexList[0].normal;
                UIVertex centralVertex = new UIVertex
                {
                    position = new Vector3(bounds.center.x, bounds.center.y, baseZ),
                    normal = baseNormal,
                    uv0 = new Vector2(0.5f, 0.5f),
                    color = Color.white
                };

                for (int index = 0; index < RADIALSTEPS; index++)
                {
                    float angleRad = (float)index * 360f / RADIALSTEPS * Mathf.Deg2Rad;
                    float cosX = Mathf.Cos(angleRad);
                    float sinY = Mathf.Sin(angleRad);
                    UIVertex rimVertex = new UIVertex
                    {
                        position = new Vector3(
                            bounds.center.x + cosX * radiusX,
                            bounds.center.y + sinY * radiusY,
                            baseZ),
                        normal = baseNormal,
                        uv0 = new Vector2((cosX + 1f) * 0.5f, (sinY + 1f) * 0.5f),
                        color = Color.white
                    };
                    helper.AddVert(rimVertex);
                }

                helper.AddVert(centralVertex);
                for (int index = 1; index < RADIALSTEPS; index++)
                {
                    helper.AddTriangle(index - 1, index, RADIALSTEPS);
                }

                helper.AddTriangle(0, RADIALSTEPS - 1, RADIALSTEPS);
            }

            UIVertex vertex = default;
            int totalVerts = helper.currentVertCount;
            for (int index = 0; index < totalVerts; index++)
            {
                helper.PopulateUIVertex(ref vertex, index);
                float dx = Mathf.Abs(vertex.position.x - bounds.center.x) * invWidth;
                float dy = Mathf.Abs(vertex.position.y - bounds.center.y) * invHeight;
                float t = Mathf.Clamp01(Mathf.Sqrt(dx * dx + dy * dy) * 2f - m_offset);
                vertex.color = BlendColor(vertex.color, m_effectGradient.Evaluate(t));
                helper.SetUIVertex(vertex, index);
            }
        }

        private void SplitTrianglesAtGradientStops(
            List<UIVertex> vertices,
            Rect bounds,
            float zoomOffset,
            VertexHelper helper)
        {
            List<float> stops = FindStops(zoomOffset, bounds);
            if (stops.Count == 0)
            {
                return;
            }

            helper.Clear();
            int vertexCount = vertices.Count;
            for (int index = 0; index < vertexCount; index += 3)
            {
                FillTrianglePositions(vertices, index);
                m_originIndices.Clear();
                m_starts.Clear();
                m_ends.Clear();

                for (int stopIndex = 0; stopIndex < stops.Count; stopIndex++)
                {
                    float stopValue = stops[stopIndex];
                    int initialCount = helper.currentVertCount;
                    bool hadEnds = m_ends.Count > 0;
                    bool earlyStart = false;

                    // 收集位于当前停靠点之前的三角形顶点。
                    for (int pointIndex = 0; pointIndex < 3; pointIndex++)
                    {
                        if (!m_originIndices.Contains(pointIndex) && m_trianglePositions[pointIndex] < stopValue)
                        {
                            int nextPoint = (pointIndex + 1) % 3;
                            UIVertex startVertex = vertices[pointIndex + index];
                            if (m_trianglePositions[nextPoint] > stopValue)
                            {
                                m_originIndices.Insert(0, pointIndex);
                                m_starts.Insert(0, startVertex);
                                earlyStart = true;
                            }
                            else
                            {
                                m_originIndices.Add(pointIndex);
                                m_starts.Add(startVertex);
                            }
                        }
                    }

                    if (m_originIndices.Count == 0)
                    {
                        continue;
                    }

                    if (m_originIndices.Count == 3)
                    {
                        break;
                    }

                    for (int startIndex = 0; startIndex < m_starts.Count; startIndex++)
                    {
                        helper.AddVert(m_starts[startIndex]);
                    }

                    // 计算当前停靠点与三角形边相交的两个切分顶点。
                    m_ends.Clear();
                    for (int originPos = 0; originPos < m_originIndices.Count; originPos++)
                    {
                        int originIndex = m_originIndices[originPos];
                        int oppositeIndex = (originIndex + 1) % 3;
                        if (m_trianglePositions[oppositeIndex] < stopValue)
                        {
                            oppositeIndex = (oppositeIndex + 1) % 3;
                        }

                        m_ends.Add(CreateSplitVertex(
                            vertices[originIndex + index],
                            vertices[oppositeIndex + index],
                            stopValue));
                    }

                    if (m_ends.Count == 1)
                    {
                        int oppositeIndex = (m_originIndices[0] + 2) % 3;
                        m_ends.Add(CreateSplitVertex(
                            vertices[m_originIndices[0] + index],
                            vertices[oppositeIndex + index],
                            stopValue));
                    }

                    for (int endIndex = 0; endIndex < m_ends.Count; endIndex++)
                    {
                        helper.AddVert(m_ends[endIndex]);
                    }

                    if (hadEnds)
                    {
                        helper.AddTriangle(initialCount - 2, initialCount, initialCount + 1);
                        helper.AddTriangle(initialCount - 2, initialCount + 1, initialCount - 1);
                        if (m_starts.Count > 0)
                        {
                            if (earlyStart)
                            {
                                helper.AddTriangle(initialCount - 2, initialCount + 3, initialCount);
                            }
                            else
                            {
                                helper.AddTriangle(initialCount + 1, initialCount + 3, initialCount - 1);
                            }
                        }
                    }
                    else
                    {
                        int currentCount = helper.currentVertCount;
                        helper.AddTriangle(initialCount, currentCount - 2, currentCount - 1);
                        if (m_starts.Count > 1)
                        {
                            helper.AddTriangle(initialCount, currentCount - 1, initialCount + 1);
                        }
                    }

                    m_starts.Clear();
                }

                // 补齐最后一个停靠点之后的剩余三角形片段。
                if (m_ends.Count > 0)
                {
                    if (m_starts.Count == 0)
                    {
                        float lastStop = stops[stops.Count - 1];
                        for (int pointIndex = 0; pointIndex < 3; pointIndex++)
                        {
                            if (!m_originIndices.Contains(pointIndex) && m_trianglePositions[pointIndex] > lastStop)
                            {
                                int nextPoint = (pointIndex + 1) % 3;
                                UIVertex endVertex = vertices[pointIndex + index];
                                if (m_trianglePositions[nextPoint] > lastStop)
                                {
                                    m_starts.Insert(0, endVertex);
                                }
                                else
                                {
                                    m_starts.Add(endVertex);
                                }
                            }
                        }
                    }

                    for (int startIndex = 0; startIndex < m_starts.Count; startIndex++)
                    {
                        helper.AddVert(m_starts[startIndex]);
                    }

                    int currentCount = helper.currentVertCount;
                    if (m_starts.Count > 1)
                    {
                        helper.AddTriangle(currentCount - 4, currentCount - 2, currentCount - 1);
                        helper.AddTriangle(currentCount - 4, currentCount - 1, currentCount - 3);
                    }
                    else if (m_starts.Count > 0)
                    {
                        helper.AddTriangle(currentCount - 3, currentCount - 1, currentCount - 2);
                    }
                }
                else
                {
                    helper.AddVert(vertices[index]);
                    helper.AddVert(vertices[index + 1]);
                    helper.AddVert(vertices[index + 2]);
                    int currentCount = helper.currentVertCount;
                    helper.AddTriangle(currentCount - 3, currentCount - 2, currentCount - 1);
                }
            }
        }

        private void FillTrianglePositions(List<UIVertex> vertices, int startIndex)
        {
            if (m_gradientType == EGradientType.Horizontal)
            {
                m_trianglePositions[0] = vertices[startIndex].position.x;
                m_trianglePositions[1] = vertices[startIndex + 1].position.x;
                m_trianglePositions[2] = vertices[startIndex + 2].position.x;
            }
            else
            {
                m_trianglePositions[0] = vertices[startIndex].position.y;
                m_trianglePositions[1] = vertices[startIndex + 1].position.y;
                m_trianglePositions[2] = vertices[startIndex + 2].position.y;
            }
        }

        private List<float> FindStops(float zoomOffset, Rect bounds)
        {
            m_gradientStops.Clear();
            float effectiveOffset = m_offset * (1f - zoomOffset);
            float startBoundary = zoomOffset - effectiveOffset;
            float endBoundary = (1f - zoomOffset) - effectiveOffset;
            float safeZoom = Mathf.Max(0.01f, m_zoom);

            GradientColorKey[] colorKeys = m_effectGradient.colorKeys;
            for (int index = 0; index < colorKeys.Length; index++)
            {
                float time = colorKeys[index].time;
                if (time >= endBoundary)
                {
                    break;
                }

                if (time > startBoundary)
                {
                    m_gradientStops.Add((time - startBoundary) * safeZoom);
                }
            }

            GradientAlphaKey[] alphaKeys = m_effectGradient.alphaKeys;
            for (int index = 0; index < alphaKeys.Length; index++)
            {
                float time = alphaKeys[index].time;
                if (time >= endBoundary)
                {
                    break;
                }

                if (time > startBoundary)
                {
                    m_gradientStops.Add((time - startBoundary) * safeZoom);
                }
            }

            bool isVertical = m_gradientType == EGradientType.Vertical;
            float min = isVertical ? bounds.yMin : bounds.xMin;
            float size = isVertical ? bounds.height : bounds.width;

            m_gradientStops.Sort();
            for (int index = 0; index < m_gradientStops.Count; index++)
            {
                m_gradientStops[index] = (m_gradientStops[index] * size) + min;
                if (index > 0 && Math.Abs(m_gradientStops[index] - m_gradientStops[index - 1]) < 2f)
                {
                    m_gradientStops.RemoveAt(index);
                    index--;
                }
            }

            return m_gradientStops;
        }

        private UIVertex CreateSplitVertex(UIVertex vertex1, UIVertex vertex2, float stop)
        {
            if (m_gradientType == EGradientType.Horizontal)
            {
                float dx = vertex1.position.x - vertex2.position.x;
                float ratio = Mathf.Abs(dx) > EPSILON ? (vertex1.position.x - stop) / dx : 0f;
                float dy = vertex1.position.y - vertex2.position.y;
                float uvx = vertex1.uv0.x - vertex2.uv0.x;
                float uvy = vertex1.uv0.y - vertex2.uv0.y;
                return new UIVertex
                {
                    position = new Vector3(stop, vertex1.position.y - (dy * ratio), vertex1.position.z),
                    normal = vertex1.normal,
                    uv0 = new Vector2(vertex1.uv0.x - (uvx * ratio), vertex1.uv0.y - (uvy * ratio)),
                    color = Color.white
                };
            }

            float verticalDelta = vertex1.position.y - vertex2.position.y;
            float verticalRatio = Mathf.Abs(verticalDelta) > EPSILON
                ? (vertex1.position.y - stop) / verticalDelta
                : 0f;
            float horizontalDelta = vertex1.position.x - vertex2.position.x;
            float deltaUvX = vertex1.uv0.x - vertex2.uv0.x;
            float deltaUvY = vertex1.uv0.y - vertex2.uv0.y;
            return new UIVertex
            {
                position = new Vector3(vertex1.position.x - (horizontalDelta * verticalRatio), stop, vertex1.position.z),
                normal = vertex1.normal,
                uv0 = new Vector2(
                    vertex1.uv0.x - (deltaUvX * verticalRatio),
                    vertex1.uv0.y - (deltaUvY * verticalRatio)),
                color = Color.white
            };
        }

        private Color BlendColor(Color colorA, Color colorB)
        {
            if (m_blendBaseColor && graphic != null)
            {
                colorA = graphic.color;
            }

            switch (m_blendMode)
            {
                case EGradientBlendMode.Add:
                    return colorA + colorB;
                case EGradientBlendMode.Multiply:
                    return colorA * colorB;
                default:
                    return colorB;
            }
        }

        private void MarkVerticesDirty()
        {
            if (graphic != null)
            {
                graphic.SetVerticesDirty();
            }
        }

        private static Rect GetBounds(List<UIVertex> vertices)
        {
            float left = vertices[0].position.x;
            float right = left;
            float bottom = vertices[0].position.y;
            float top = bottom;

            for (int index = vertices.Count - 1; index >= 1; index--)
            {
                float x = vertices[index].position.x;
                float y = vertices[index].position.y;
                if (x > right)
                {
                    right = x;
                }
                else if (x < left)
                {
                    left = x;
                }

                if (y > top)
                {
                    top = y;
                }
                else if (y < bottom)
                {
                    bottom = y;
                }
            }

            return new Rect(left, bottom, right - left, top - bottom);
        }

        private static Gradient CreateDefaultGradient()
        {
            Gradient gradient = new Gradient();
            gradient.SetKeys(
                new[]
                {
                    new GradientColorKey(Color.black, 0f),
                    new GradientColorKey(Color.white, 1f)
                },
                new[]
                {
                    new GradientAlphaKey(1f, 0f),
                    new GradientAlphaKey(1f, 1f)
                });
            return gradient;
        }
    }
}
