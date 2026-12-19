// FirstPersonController —— 移动端第一人称控制器
// · 左手虚拟摇杆移动，右手滑动转视角，右下按钮开火/换弹/跳
// · 也支持 PC 编辑器调试：WASD + 鼠标（右键按住锁定光标）
// · 镜头：走路 HeadBob、落地压腿、开火震动、后坐力回弹
using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace PowderCity
{
    public class FirstPersonController : MonoBehaviour
    {
        public static FirstPersonController Instance { get; private set; }

        [Header("移动")]
        public float walkSpeed = 4.6f;
        public float sprintSpeed = 7.2f;
        public float jumpHeight = 1.25f;
        public float gravity = -22f;
        public float acceleration = 26f;
        public float airControl = 0.35f;
        public float mobileLookSensitivity = 0.16f;   // 度/像素
        public float mouseSensitivity = 2.2f;

        [Header("镜头")]
        public Transform head;
        public float headHeight = 1.68f;
        public float bobAmplitude = 0.035f;
        public float bobFrequency = 9.5f;
        public float shakeDecay = 7f;

        [Header("输入源（由 MobileInputRouter 注入）")]
        public Vector2 moveInput;            // x=左右, y=前后 (0..1)
        public Vector2 lookDelta;            // 本帧视角增量(像素)
        public bool sprintHeld;
        public bool jumpPressed;
        public bool fireHeld;
        public bool firePressed;
        public bool reloadPressed;

        public bool inputLocked = false;     // 换弹/死亡/暂停时禁用移动

        CharacterController _cc;
        Vector3 _velocity;
        float _yaw;
        float _pitch;
        float _recoilPitch;                  // 尚未回正的抬枪量
        float _recoilYaw;
        float _shake;
        float _bobTime;
        float _verticalVel;
        float _landKick;

        public float Yaw => _yaw;
        public float Pitch => _pitch;
        public bool IsGrounded => _cc != null && _cc.isGrounded;
        public float MoveSpeed2D => new Vector2(_velocity.x, _velocity.z).magnitude;

        public event Action OnJumped;
        public event Action<float> OnLanded;

        void Awake()
        {
            Instance = this;
            _cc = GetComponent<CharacterController>();
            if (head == null) head = transform;
            _yaw = transform.eulerAngles.y;
            _pitch = 0f;
        }

        void Start()
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        void Update()
        {
            ReadEditorInput();
            ReadMouseLook();
            Look();
            Move(Time.deltaTime);
            UpdateCamera(Time.deltaTime);
            ConsumeFlags();
        }

        // ---------------- 编辑器 / PC 调试输入 ----------------
        void ReadEditorInput()
        {
            if (Application.isMobilePlatform) return;

            Vector2 mv = Vector2.zero;
            if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) mv.y += 1f;
            if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) mv.y -= 1f;
            if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) mv.x += 1f;
            if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) mv.x -= 1f;
            if (mv.sqrMagnitude > 0.001f) moveInput = Vector2.ClampMagnitude(mv, 1f);

            if (Input.GetKey(KeyCode.LeftShift)) sprintHeld = true;
            if (Input.GetKeyDown(KeyCode.Space)) jumpPressed = true;
            if (Input.GetKeyDown(KeyCode.R)) reloadPressed = true;
            if (Input.GetMouseButtonDown(0)) firePressed = true;
            if (Input.GetMouseButton(0)) fireHeld = true;
            if (Input.GetMouseButtonUp(0)) fireHeld = false;
        }

        void ReadMouseLook()
        {
            if (Application.isMobilePlatform) return;
            // 右键按住时锁定光标并转视角
            if (Input.GetMouseButtonDown(1))
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
            if (Input.GetMouseButtonUp(1))
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
            if (Cursor.lockState == CursorLockMode.Locked)
            {
                lookDelta.x += Input.GetAxisRaw("Mouse X") * 12f;
                lookDelta.y += Input.GetAxisRaw("Mouse Y") * 12f;
            }
        }

        // ---------------- 视角 ----------------
        void Look()
        {
            if (!inputLocked && lookDelta.sqrMagnitude > 0.0001f)
            {
                float sens = Application.isMobilePlatform ? mobileLookSensitivity : mouseSensitivity * 0.08f;
                float dy = lookDelta.x * sens;
                float dp = -lookDelta.y * sens;

                // PC 上鼠标灵敏度与手机滑屏的像素量纲不同，这里做一次归一化
                if (!Application.isMobilePlatform)
                {
                    dy = lookDelta.x * mouseSensitivity * 0.1f * 0.16f * 6f;
                    dp = -lookDelta.y * mouseSensitivity * 0.1f * 0.16f * 6f;
                }

                _yaw += dy;
                _pitch = Mathf.Clamp(_pitch + dp, -85f, 85f);
                lookDelta = Vector2.zero;
            }

            // 后坐力回正
            if (Mathf.Abs(_recoilPitch) > 0.001f)
            {
                float back = Mathf.Min(Mathf.Abs(_recoilPitch), 14f * Time.deltaTime);
                _recoilPitch -= Mathf.Sign(_recoilPitch) * back;
            }
            if (Mathf.Abs(_recoilYaw) > 0.001f)
            {
                float back = Mathf.Min(Mathf.Abs(_recoilYaw), 10f * Time.deltaTime);
                _recoilYaw -= Mathf.Sign(_recoilYaw) * back;
            }

            transform.rotation = Quaternion.Euler(0f, _yaw, 0f);
        }

        // ---------------- 移动 ----------------
        void Move(float dt)
        {
            Vector2 inp = inputLocked ? Vector2.zero : moveInput;
            Vector3 wish = transform.right * inp.x + transform.forward * inp.y;

            float targetSpeed = (sprintHeld ? sprintSpeed : walkSpeed) * Mathf.Clamp01(inp.magnitude);
            Vector3 wishVel = wish * targetSpeed;

            float ctrl = _cc.isGrounded ? 1f : airControl;
            Vector3 horiz = new Vector3(_velocity.x, 0f, _velocity.z);
            horiz = Vector3.MoveTowards(horiz, wishVel, acceleration * ctrl * dt);
            _velocity.x = horiz.x;
            _velocity.z = horiz.z;

            if (_cc.isGrounded)
            {
                if (_verticalVel < 0f) _verticalVel = -2f;
                if (jumpPressed && !inputLocked)
                {
                    _verticalVel = Mathf.Sqrt(jumpHeight * -2f * gravity);
                    OnJumped?.Invoke();
                }
            }
            _verticalVel += gravity * dt;
            _velocity.y = _verticalVel;

            bool wasGrounded = _cc.isGrounded;
            _cc.Move(_velocity * dt);

            if (!wasGrounded && _cc.isGrounded)
            {
                _landKick = Mathf.Clamp(-_verticalVel * 0.012f, 0.02f, 0.12f);
                OnLanded?.Invoke(Mathf.Abs(_verticalVel));
            }
            _landKick = Mathf.Lerp(_landKick, 0f, 1f - Mathf.Exp(-9f * dt));
        }

        // ---------------- 镜头 ----------------
        void UpdateCamera(float dt)
        {
            if (head == null) return;

            float speed = MoveSpeed2D;
            if (speed > 0.2f && _cc.isGrounded)
            {
                _bobTime += dt * bobFrequency * Mathf.Clamp(speed / walkSpeed, 0.6f, 1.5f);
            }
            float bob = Mathf.Sin(_bobTime) * bobAmplitude * Mathf.Clamp01(speed / walkSpeed);
            float sway = Mathf.Cos(_bobTime * 0.5f) * bobAmplitude * 0.5f * Mathf.Clamp01(speed / walkSpeed);

            _shake = Mathf.Max(0f, _shake - shakeDecay * dt);
            float sh = _shake;
            float shPitch = (Mathf.PerlinNoise(Time.time * 37f, 0.13f) - 0.5f) * 2f * sh * 2.2f;
            float shYaw = (Mathf.PerlinNoise(0.71f, Time.time * 33f) - 0.5f) * 2f * sh * 2.2f;

            head.localPosition = new Vector3(sway, headHeight + bob - _landKick, 0f);
            head.localRotation = Quaternion.Euler(
                _pitch + _recoilPitch + shPitch - _landKick * 40f,
                _recoilYaw + shYaw,
                sh * (Mathf.PerlinNoise(Time.time * 21f, 0.5f) - 0.5f) * 1.6f);
        }

        void ConsumeFlags()
        {
            jumpPressed = false;
            reloadPressed = false;
        }

        // ---------------- 对外 API ----------------
        /// <summary>开火时调用：抬枪 + 震屏</summary>
        public void AddRecoil(float pitchDeg, float yawDeg, float shake)
        {
            _recoilPitch += pitchDeg * 0.55f;
            _recoilYaw += UnityEngine.Random.Range(-yawDeg, yawDeg);
            _pitch = Mathf.Clamp(_pitch + pitchDeg * 0.45f, -85f, 85f);
            _shake = Mathf.Max(_shake, shake);
        }

        public void AddShake(float amount)
        {
            _shake = Mathf.Max(_shake, amount);
        }

        public void Teleport(Vector3 pos, float yaw)
        {
            _cc.enabled = false;
            transform.position = pos;
            _yaw = yaw;
            transform.rotation = Quaternion.Euler(0f, _yaw, 0f);
            _velocity = Vector3.zero;
            _verticalVel = 0f;
            _cc.enabled = true;
        }

        public Vector3 EyePosition => head != null ? head.position : transform.position + Vector3.up * headHeight;
        public Vector3 EyeForward => Quaternion.Euler(_pitch + _recoilPitch, _yaw + _recoilYaw, 0f) * Vector3.forward;
    }
}
