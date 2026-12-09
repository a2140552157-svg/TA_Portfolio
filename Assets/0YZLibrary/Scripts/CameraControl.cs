using UnityEngine;

/// <summary>
/// 1:1 复刻 Unity Scene 视图的相机控制脚本
/// 特性：帧率无关的指数阻尼平滑、彻底解决右键按下视角乱飘/跳变问题
/// </summary>
[DisallowMultipleComponent]
public class SceneViewCameraController : MonoBehaviour
{
    [Header("漫游移动 (右键 + WASD / QE)")]
    [Tooltip("基础飞行速度")]
    public float flySpeed = 10f;
    [Tooltip("按住 Shift 时的加速倍率")]
    public float boostMultiplier = 3f;
    [Tooltip("右键按住时滚轮调节速度的最小值")]
    public float minFlySpeed = 1f;
    [Tooltip("右键按住时滚轮调节速度的最大值")]
    public float maxFlySpeed = 100f;

    [Header("旋转、平移与缩放灵敏度")]
    [Tooltip("右键观察 / Alt+左键环绕 的旋转灵敏度")]
    public float lookSensitivity = 2.5f;
    [Tooltip("中键平移灵敏度（会自动随焦点距离动态缩放）")]
    public float panSensitivity = 0.08f;
    [Tooltip("滚轮缩放灵敏度")]
    public float zoomSensitivity = 0.15f;
    [Tooltip("Alt + 右键拖动缩放的灵敏度")]
    public float altZoomSensitivity = 0.02f;

    [Header("丝滑阻尼 (数值越大越跟手，越小越柔和)")]
    [Range(1f, 30f)] public float positionDamping = 14f;
    [Range(1f, 30f)] public float rotationDamping = 18f;

    [Header("焦点与光标设置")]
    [Tooltip("按下 F 键时聚焦的目标（为空则聚焦世界原点）")]
    public Transform focusTarget;
    [Tooltip("默认焦点距离")]
    public float defaultPivotDistance = 10f;
    [Tooltip("最小焦点距离，防止滚轮无限推进后平移失灵")]
    public float minPivotDistance = 0.5f;
    [Tooltip("右键旋转时是否锁定光标（支持 360° 无限旋转）")]
    public bool lockCursorOnRightClick = true;

    // 内部状态：目标值与当前平滑值
    private Vector3 _targetPosition;
    private Vector3 _currentPosition;

    // 使用连续累加的 Yaw / Pitch，避免越过 360° 时发生插值回弹
    private float _targetYaw;
    private float _currentYaw;
    private float _targetPitch;
    private float _currentPitch;

    // 虚拟焦点（用于 Alt+左键环绕、中键平移距离自适应）
    private Vector3 _pivot;
    private float _pivotDistance;

    // 防乱飘核心：按下鼠标键或切换光标锁定状态后的跳过帧计数
    private int _skipMouseFrames;
    private bool _isRightDragging;

    private void OnEnable()
    {
        SyncFromTransform();
    }

    /// <summary>
    /// 从当前 Transform 同步内部状态，防止启用脚本或外部修改相机后第一帧发生跳变
    /// </summary>
    public void SyncFromTransform()
    {
        _targetPosition = _currentPosition = transform.position;

        Vector3 euler = transform.eulerAngles;
        _targetYaw = _currentYaw = euler.y;

        // 关键防飘点 1：Unity 的 eulerAngles.x 范围是 [0, 360)
        // 例如抬头 10° 时 euler.x 是 350° 而非 -10°，必须归一化到 [-180, 180] 再钳制
        float normalizedPitch = euler.x > 180f ? euler.x - 360f : euler.x;
        _targetPitch = _currentPitch = Mathf.Clamp(normalizedPitch, -89f, 89f);

        _pivotDistance = Mathf.Max(defaultPivotDistance, minPivotDistance);
        Quaternion rot = Quaternion.Euler(_targetPitch, _targetYaw, 0f);
        _pivot = _targetPosition + rot * Vector3.forward * _pivotDistance;
    }

    private void Update()
    {
        float dt = Time.unscaledDeltaTime;

        bool altHeld = Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt);
        bool rmbDown = Input.GetMouseButtonDown(1);
        bool rmbHeld = Input.GetMouseButton(1);
        bool rmbUp = Input.GetMouseButtonUp(1);
        bool mmbDown = Input.GetMouseButtonDown(2);
        bool mmbHeld = Input.GetMouseButton(2);
        bool lmbDown = Input.GetMouseButtonDown(0);
        bool lmbHeld = Input.GetMouseButton(0);

        // 关键防飘点 2：右键按下时锁定光标，并跳过接下来 2 帧的鼠标增量
        // 彻底吞掉操作系统将光标瞬移到屏幕中心时产生的异常 Delta 尖峰
        if (rmbDown)
        {
            _isRightDragging = true;
            _skipMouseFrames = 2;
            if (lockCursorOnRightClick && !altHeld)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
        }
        else if (mmbDown || (altHeld && lmbDown))
        {
            _skipMouseFrames = 1;
        }

        if (rmbUp || (!rmbHeld && _isRightDragging))
        {
            _isRightDragging = false;
            if (Cursor.lockState == CursorLockMode.Locked)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
        }

        // 关键防飘点 3：使用 GetAxisRaw 替代 GetAxis
        // GetAxis 自带 Input Manager 惯性平滑，松开后再按下会残留上一帧的加速度导致视角漂移
        float mouseX = Input.GetAxisRaw("Mouse X");
        float mouseY = Input.GetAxisRaw("Mouse Y");
        float scroll = Input.GetAxisRaw("Mouse ScrollWheel");

        if (_skipMouseFrames > 0)
        {
            _skipMouseFrames--;
            mouseX = 0f;
            mouseY = 0f;
        }

        Quaternion targetRot = Quaternion.Euler(_targetPitch, _targetYaw, 0f);

        // 1. Alt + 左键：绕焦点环绕 (Orbit)
        if (altHeld && lmbHeld)
        {
            _targetYaw += mouseX * lookSensitivity;
            _targetPitch = Mathf.Clamp(_targetPitch - mouseY * lookSensitivity, -89f, 89f);

            targetRot = Quaternion.Euler(_targetPitch, _targetYaw, 0f);
            _targetPosition = _pivot - targetRot * Vector3.forward * _pivotDistance;
        }
        // 2. Alt + 右键：平滑推拉缩放 (Scene 视图经典操作)
        else if (altHeld && rmbHeld)
        {
            float zoomDelta = (mouseX - mouseY) * Mathf.Max(_pivotDistance, 1f) * altZoomSensitivity;
            ApplyDollyZoom(zoomDelta, targetRot);
        }
        // 3. 右键按住：第一人称自由观察 + WASD/QE 飞行 + 滚轮调速
        else if (rmbHeld)
        {
            // 视角旋转
            _targetYaw += mouseX * lookSensitivity;
            _targetPitch = Mathf.Clamp(_targetPitch - mouseY * lookSensitivity, -89f, 89f);
            targetRot = Quaternion.Euler(_targetPitch, _targetYaw, 0f);

            // 滚轮实时调整飞行速度（与 Scene 视图一致）
            if (Mathf.Abs(scroll) > 0.0001f)
            {
                flySpeed = Mathf.Clamp(flySpeed * (1f + scroll * 0.25f), minFlySpeed, maxFlySpeed);
            }

            // WASD 相对相机朝向移动，Q/E 沿世界 Y 轴升降
            Vector3 moveDir = Vector3.zero;
            if (Input.GetKey(KeyCode.W)) moveDir += targetRot * Vector3.forward;
            if (Input.GetKey(KeyCode.S)) moveDir -= targetRot * Vector3.forward;
            if (Input.GetKey(KeyCode.D)) moveDir += targetRot * Vector3.right;
            if (Input.GetKey(KeyCode.A)) moveDir -= targetRot * Vector3.right;
            if (Input.GetKey(KeyCode.E)) moveDir += Vector3.up;
            if (Input.GetKey(KeyCode.Q)) moveDir -= Vector3.up;

            if (moveDir.sqrMagnitude > 1f)
            {
                moveDir.Normalize();
            }

            float speed = flySpeed * (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift) ? boostMultiplier : 1f);
            _targetPosition += moveDir * (speed * dt);

            // 同步更新虚拟焦点，确保松开右键后立刻 Alt 环绕时焦点自然在视线正前方
            _pivot = _targetPosition + targetRot * Vector3.forward * _pivotDistance;
        }
        // 4. 鼠标中键：屏幕平面平移 (Pan)
        else if (mmbHeld)
        {
            float panScale = Mathf.Max(_pivotDistance, 1f) * panSensitivity;
            Vector3 right = targetRot * Vector3.right;
            Vector3 up = targetRot * Vector3.up;
            Vector3 panOffset = (-right * mouseX - up * mouseY) * panScale;

            _targetPosition += panOffset;
            _pivot += panOffset;
        }
        // 5. 未按右键时滚轮：前后推拉缩放 (Dolly Zoom)
        else if (Mathf.Abs(scroll) > 0.0001f)
        {
            float zoomDelta = scroll * Mathf.Max(_pivotDistance, 1f) * zoomSensitivity * 10f;
            ApplyDollyZoom(zoomDelta, targetRot);
        }

        // 6. F 键：聚焦目标物体（或世界原点）
        if (Input.GetKeyDown(KeyCode.F))
        {
            FocusOnTarget();
        }
    }

    private void LateUpdate()
    {
        // 帧率无关的指数衰减阻尼公式：t = 1 - exp(-k * dt)
        // 采用增量写入（静止时零覆写），确保与 BurstSequenceController 的 3D 相机震退/抬头叠加和平共处
        float dt = Time.unscaledDeltaTime;
        float posT = 1f - Mathf.Exp(-positionDamping * dt);
        float rotT = 1f - Mathf.Exp(-rotationDamping * dt);

        Vector3 nextPos = Vector3.Lerp(_currentPosition, _targetPosition, posT);
        Vector3 posStep = nextPos - _currentPosition;
        if (posStep.sqrMagnitude > 1e-10f)
        {
            transform.position += posStep;
            _currentPosition = nextPos;
        }

        float nextYaw = Mathf.Lerp(_currentYaw, _targetYaw, rotT);
        float nextPitch = Mathf.Lerp(_currentPitch, _targetPitch, rotT);
        if (Mathf.Abs(nextYaw - _currentYaw) > 1e-4f || Mathf.Abs(nextPitch - _currentPitch) > 1e-4f)
        {
            Quaternion prevRot = Quaternion.Euler(_currentPitch, _currentYaw, 0f);
            Quaternion nextRot = Quaternion.Euler(nextPitch, nextYaw, 0f);
            transform.rotation = Quaternion.Normalize(nextRot * Quaternion.Inverse(prevRot) * transform.rotation);
            _currentYaw = nextYaw;
            _currentPitch = nextPitch;
        }
    }

    private void ApplyDollyZoom(float zoomDelta, Quaternion targetRot)
    {
        _targetPosition += targetRot * Vector3.forward * zoomDelta;

        if (_pivotDistance - zoomDelta > minPivotDistance)
        {
            _pivotDistance -= zoomDelta;
        }
        else
        {
            // 推近到超过最小焦点距离时，同步把焦点往前推，模拟 Scene 视图无限前进效果
            _pivotDistance = minPivotDistance;
            _pivot = _targetPosition + targetRot * Vector3.forward * _pivotDistance;
        }
    }

    /// <summary>
    /// 聚焦到 focusTarget（如果未指定，则聚焦到世界原点）
    /// </summary>
    public void FocusOnTarget()
    {
        Vector3 center = focusTarget != null ? focusTarget.position : Vector3.zero;
        float distance = defaultPivotDistance;

        // 如果目标带有 Renderer，自动根据包围盒大小计算合适的观察距离
        if (focusTarget != null && focusTarget.TryGetComponent(out Renderer rend))
        {
            center = rend.bounds.center;
            distance = Mathf.Max(rend.bounds.extents.magnitude * 2.5f, minPivotDistance);
        }

        _pivot = center;
        _pivotDistance = distance;
        Quaternion targetRot = Quaternion.Euler(_targetPitch, _targetYaw, 0f);
        _targetPosition = _pivot - targetRot * Vector3.forward * _pivotDistance;
    }

    private void OnDisable()
    {
        if (Cursor.lockState == CursorLockMode.Locked)
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
    }
}