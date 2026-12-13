using UnityEngine;
using UnityEngine.EventSystems;

namespace AlloyFramework.GM
{
    /// <summary>
    /// 为 GM 入口按钮提供拖拽移动与父级安全区边界限制能力，拖拽时自动屏蔽点击避免误开 GM 面板。
    /// </summary>
    internal sealed class GMEntryDragHandler : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        private const float EDGEPADDING = 8f; // 拖动限制时与父容器安全区边缘保留的最小边距。
        private const int INVALIDPOINTERID = int.MinValue; // 未处于拖拽状态时的无效指针标识。

        private RectTransform m_buttonRect; // 当前可拖动按钮的矩形变换。
        private RectTransform m_boundsRect; // 限制拖动范围的父级安全区容器。
        private Vector2 m_pointerOffset; // 开始拖动瞬间按钮局部原点与指针局部坐标的偏移量。
        private bool m_isDragging; // 当前是否正在执行拖动。
        private int m_activePointerID = INVALIDPOINTERID; // 当前持有拖动权的指针标识。

        /// <summary>
        /// 在开始拖动时取消按钮点击资格并记录局部抓点偏移，防止按钮跳变与松手误触。
        /// </summary>
        /// <param name="eventData">当前指针拖动事件数据。</param>
        public void OnBeginDrag(PointerEventData eventData)
        {
            if (eventData == null || !IsAllowedDragPointer(eventData))
            {
                return;
            }

            if (!EnsureRectTransforms())
            {
                return;
            }

            // 拖动成立后立即通知按钮退出按下态并撤销本次点击资格，避免松手时打开 GM 面板。
            ExecuteEvents.Execute(gameObject, eventData, ExecuteEvents.pointerUpHandler);
            eventData.eligibleForClick = false;
            eventData.pointerPress = null;
            eventData.rawPointerPress = null;

            Camera eventCamera = ResolveEventCamera(eventData);
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                m_boundsRect,
                eventData.position,
                eventCamera,
                out Vector2 localPointerPosition))
            {
                return;
            }

            Vector3 currentLocalPosition = m_buttonRect.localPosition;
            m_pointerOffset = new Vector2(currentLocalPosition.x, currentLocalPosition.y) - localPointerPosition;
            m_isDragging = true;
            m_activePointerID = eventData.pointerId;
        }

        /// <summary>
        /// 跟随当前指针实时移动按钮，并将按钮完整约束在父级安全区范围内。
        /// </summary>
        /// <param name="eventData">当前指针拖动事件数据。</param>
        public void OnDrag(PointerEventData eventData)
        {
            if (!m_isDragging || eventData == null || eventData.pointerId != m_activePointerID)
            {
                return;
            }

            if (!EnsureRectTransforms())
            {
                return;
            }

            Camera eventCamera = ResolveEventCamera(eventData);
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                m_boundsRect,
                eventData.position,
                eventCamera,
                out Vector2 localPointerPosition))
            {
                return;
            }

            Vector2 targetPosition = localPointerPosition + m_pointerOffset;
            ApplyClampedLocalPosition(targetPosition);
        }

        /// <summary>
        /// 结束本次拖动并校正按钮最终边界位置。
        /// </summary>
        /// <param name="eventData">当前指针拖动事件数据。</param>
        public void OnEndDrag(PointerEventData eventData)
        {
            if (!m_isDragging)
            {
                return;
            }

            if (eventData != null && eventData.pointerId != m_activePointerID)
            {
                return;
            }

            m_isDragging = false;
            m_activePointerID = INVALIDPOINTERID;
            ClampCurrentPosition();
        }

        private void Awake()
        {
            EnsureRectTransforms();
        }

        private void OnDisable()
        {
            m_isDragging = false;
            m_activePointerID = INVALIDPOINTERID;
        }

        private void OnRectTransformDimensionsChange()
        {
            if (isActiveAndEnabled && !m_isDragging)
            {
                ClampCurrentPosition();
            }
        }

        private bool EnsureRectTransforms()
        {
            if (m_buttonRect == null)
            {
                m_buttonRect = transform as RectTransform;
            }

            if (m_boundsRect == null && m_buttonRect != null)
            {
                m_boundsRect = m_buttonRect.parent as RectTransform;
            }

            return m_buttonRect != null && m_boundsRect != null;
        }

        private static bool IsAllowedDragPointer(PointerEventData eventData)
        {
            // 移动端触摸指针 pointerId >= 0 直接放行；桌面端仅允许鼠标左键拖动。
            if (eventData.pointerId >= 0)
            {
                return true;
            }

            return eventData.button == PointerEventData.InputButton.Left;
        }

        private Camera ResolveEventCamera(PointerEventData eventData)
        {
            if (eventData.pressEventCamera != null)
            {
                return eventData.pressEventCamera;
            }

            if (eventData.enterEventCamera != null)
            {
                return eventData.enterEventCamera;
            }

            Canvas parentCanvas = GetComponentInParent<Canvas>();
            if (parentCanvas == null || parentCanvas.renderMode == RenderMode.ScreenSpaceOverlay)
            {
                return null;
            }

            return parentCanvas.worldCamera;
        }

        private void ClampCurrentPosition()
        {
            if (!EnsureRectTransforms())
            {
                return;
            }

            Vector3 currentLocalPosition = m_buttonRect.localPosition;
            ApplyClampedLocalPosition(new Vector2(currentLocalPosition.x, currentLocalPosition.y));
        }

        private void ApplyClampedLocalPosition(Vector2 targetLocalPosition)
        {
            Rect boundsRect = m_boundsRect.rect;
            Rect buttonRect = m_buttonRect.rect;
            Vector3 localScale = m_buttonRect.localScale;
            float scaleX = Mathf.Abs(localScale.x);
            float scaleY = Mathf.Abs(localScale.y);

            // 按按钮自身枢轴与尺寸计算局部坐标合法区间，兼容任意锚点与安全区缩放。
            float minX = boundsRect.xMin + EDGEPADDING - buttonRect.xMin * scaleX;
            float maxX = boundsRect.xMax - EDGEPADDING - buttonRect.xMax * scaleX;
            float minY = boundsRect.yMin + EDGEPADDING - buttonRect.yMin * scaleY;
            float maxY = boundsRect.yMax - EDGEPADDING - buttonRect.yMax * scaleY;

            float clampedX = minX <= maxX
                ? Mathf.Clamp(targetLocalPosition.x, minX, maxX)
                : (minX + maxX) * 0.5f;
            float clampedY = minY <= maxY
                ? Mathf.Clamp(targetLocalPosition.y, minY, maxY)
                : (minY + maxY) * 0.5f;

            Vector3 currentLocalPosition = m_buttonRect.localPosition;
            m_buttonRect.localPosition = new Vector3(clampedX, clampedY, currentLocalPosition.z);
        }
    }
}
