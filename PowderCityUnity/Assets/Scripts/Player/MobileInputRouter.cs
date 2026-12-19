// MobileInputRouter —— 手机触屏输入的集中管理
// · 左下角虚拟摇杆（区域 + 摇杆盘 + 摇杆帽），支持任意手指、不依赖 InputSystem 资产
// · 屏幕右侧除了按钮之外的区域拖动 = 转视角
// · 右下角：开火（按住）、换弹、跳跃、冲刺、武器切换
// 用 OnGUI 绘制（极轻量），不依赖 UGUI 资源；想用 UGUI 做皮肤就保留输入逻辑替换绘制部分。
using System.Collections.Generic;
using UnityEngine;

namespace PowderCity
{
    public class MobileInputRouter : MonoBehaviour
    {
        public FirstPersonController controller;
        public WeaponSystem weaponSystem;

        [Header("虚拟摇杆（屏幕坐标，左下）")]
        public float stickRadius = 120f;          // 摇杆盘半径（像素，会乘 UIScale）
        public float stickDeadZone = 0.16f;
        public float uiScale = 1f;                // 依据屏幕短边自动计算

        [Header("视角滑动")]
        public float lookSensitivity = 0.22f;
        public float lookMaxPerFrame = 60f;

        [Header("编辑器调试：模拟触屏")]
        public bool editorSimulateTouch = true;

        // 运行状态
        int _stickTouchId = -1;
        Vector2 _stickCenter;
        Vector2 _stickValue;
        bool _stickActive;

        int _lookTouchId = -1;
        Vector2 _lookLast;

        bool _fireHeld;
        bool _firePressedEdge;

        readonly Dictionary<string, bool> _buttonDown = new Dictionary<string, bool>();

        // 屏幕布局（每次 Resize 重新计算）
        Rect _stickArea;
        Rect _fireRect, _reloadRect, _jumpRect, _sprintRect, _switchRect, _prevRect;
        public bool enableButtons = true;

        void Awake()
        {
            if (controller == null) controller = FindObjectOfType<FirstPersonController>();
            if (weaponSystem == null) weaponSystem = FindObjectOfType<WeaponSystem>();
            RecalcLayout();
        }

        void OnRectTransformDimensionsChange() { RecalcLayout(); }

        void RecalcLayout()
        {
            float shortSide = Mathf.Min(Screen.width, Screen.height);
            uiScale = shortSide / 1080f;
            stickRadius = 118f * uiScale;

            float margin = 32f * uiScale;
            float btn = 120f * uiScale;

            _stickArea = new Rect(0f, 0f, Screen.width * 0.42f, Screen.height * 0.52f);
            _stickCenter = new Vector2(margin + stickRadius, Screen.height - margin - stickRadius);

            // 右下角按钮组（左下角坐标系的原点是屏幕左下，OnGUI 的 y 轴朝下）
            float bx = Screen.width - margin;
            float by = Screen.height - margin;

            _fireRect   = new Rect(bx - btn,          by - btn,        btn,        btn);
            _reloadRect = new Rect(bx - btn * 2.15f,  by - btn * 0.78f, btn * 0.78f, btn * 0.78f);
            _jumpRect   = new Rect(bx - btn * 0.95f,  by - btn * 2.1f,  btn * 0.78f, btn * 0.78f);
            _sprintRect = new Rect(bx - btn * 2.1f,   by - btn * 1.85f, btn * 0.72f, btn * 0.72f);
            _switchRect = new Rect(bx - btn * 1.6f,   by - btn * 2.95f, btn * 0.72f, btn * 0.72f);
            _prevRect   = new Rect(bx - btn * 2.45f,  by - btn * 2.85f, btn * 0.6f,  btn * 0.6f);
        }

        void Update()
        {
            if (controller == null) return;

            // 清空边沿状态
            _firePressedEdge = false;

            bool useTouch = Application.isMobilePlatform || editorSimulateTouch;
            if (useTouch) HandleTouch();
            else HandleDesktopFallback();

            ApplyToController();

            if (weaponSystem != null)
            {
                if (_firePressedEdge) weaponSystem.OnFirePressed();
                weaponSystem.SetFireHeld(_fireHeld);
                if (controller.reloadPressed) weaponSystem.StartReload();
            }
        }

        void HandleDesktopFallback()
        {
            // 让 FirstPersonController 自己读键鼠（WASD / 鼠标 / 空格）
            _fireHeld = Input.GetMouseButton(0);
            if (Input.GetMouseButtonDown(0)) _firePressedEdge = true;
            if (Input.GetKeyDown(KeyCode.R)) controller.reloadPressed = true;
            if (weaponSystem != null)
            {
                if (Input.GetKeyDown(KeyCode.Alpha1)) weaponSystem.SetWeapon(0);
                if (Input.GetKeyDown(KeyCode.Alpha2)) weaponSystem.SetWeapon(1);
                if (Input.GetKeyDown(KeyCode.Alpha3)) weaponSystem.SetWeapon(2);
                if (Input.GetKeyDown(KeyCode.Alpha4)) weaponSystem.SetWeapon(3);
                if (Input.GetKeyDown(KeyCode.Alpha5)) weaponSystem.SetWeapon(4);
                if (Input.GetKeyDown(KeyCode.Alpha6)) weaponSystem.SetWeapon(5);
                if (Input.GetKeyDown(KeyCode.Q)) weaponSystem.CycleWeapon(-1);
                if (Input.GetKeyDown(KeyCode.E)) weaponSystem.CycleWeapon(1);
            }
        }

        // ---------------- 触屏 ----------------
        void HandleTouch()
        {
            int count = Input.touchCount;
            for (int i = 0; i < count; i++)
            {
                Touch t = Input.GetTouch(i);
                Vector2 p = ToBottomLeft(t.position);

                if (t.phase == TouchPhase.Began)
                {
                    // 1) 摇杆区：手指落在摇杆区域内即接管
                    if (_stickTouchId < 0 && _stickArea.Contains(p))
                    {
                        _stickTouchId = t.fingerId;
                        _stickActive = true;
                        // 摇杆中心跟随按下的位置（手机手感更好），但不超过盘半径
                        _stickCenter = p;
                        continue;
                    }
                    // 2) 按钮
                    if (enableButtons)
                    {
                        if (_fireRect.Contains(p))   { _fireHeld = true; _firePressedEdge = true; continue; }
                        if (_reloadRect.Contains(p)) { controller.reloadPressed = true; continue; }
                        if (_jumpRect.Contains(p))   { controller.jumpPressed = true; continue; }
                        if (_sprintRect.Contains(p)) { controller.sprintHeld = true; _sprintButtonDown = true; continue; }
                        if (_switchRect.Contains(p)) { if (weaponSystem) weaponSystem.CycleWeapon(1); continue; }
                        if (_prevRect.Contains(p))   { if (weaponSystem) weaponSystem.CycleWeapon(-1); continue; }
                    }
                    // 3) 其它区域 → 转视角
                    if (_lookTouchId < 0)
                    {
                        _lookTouchId = t.fingerId;
                        _lookLast = t.position;
                    }
                }
                else if (t.phase == TouchPhase.Moved || t.phase == TouchPhase.Stationary)
                {
                    if (t.fingerId == _stickTouchId)
                    {
                        Vector2 delta = p - _stickCenter;
                        if (delta.magnitude > stickRadius) delta = delta.normalized * stickRadius;
                        _stickValue = delta / stickRadius;
                        continue;
                    }
                    if (t.fingerId == _lookTouchId)
                    {
                        Vector2 d = t.position - _lookLast;
                        _lookLast = t.position;
                        d.x = Mathf.Clamp(d.x, -lookMaxPerFrame, lookMaxPerFrame);
                        d.y = Mathf.Clamp(d.y, -lookMaxPerFrame, lookMaxPerFrame);
                        controller.lookDelta += d * lookSensitivity;
                        continue;
                    }
                }
                else if (t.phase == TouchPhase.Ended || t.phase == TouchPhase.Canceled)
                {
                    if (t.fingerId == _stickTouchId)
                    {
                        _stickTouchId = -1; _stickActive = false; _stickValue = Vector2.zero;
                        continue;
                    }
                    if (t.fingerId == _lookTouchId)
                    {
                        _lookTouchId = -1;
                        continue;
                    }
                    // 按钮抬手：用位置判断
                    if (_fireRect.Contains(p)) { _fireHeld = false; continue; }
                    if (_sprintRect.Contains(p)) { controller.sprintHeld = false; _sprintButtonDown = false; continue; }
                }
            }

            // 兜底：如果手指数量为 0，清空状态
            if (Input.touchCount == 0)
            {
                _stickTouchId = -1; _lookTouchId = -1;
                _stickValue = Vector2.zero; _stickActive = false;
                _fireHeld = false; _sprintButtonDown = false; controller.sprintHeld = false;
            }
        }

        Vector2 ToBottomLeft(Vector2 p) => new Vector2(p.x, Screen.height - p.y);

        void ApplyToController()
        {
            Vector2 mv = _stickValue;
            if (mv.magnitude < stickDeadZone) mv = Vector2.zero;
            controller.moveInput = mv;

            // 冲刺：摇杆推满自动冲刺；或按了冲刺按钮
            if (!controller.sprintHeld)
            {
                if (mv.magnitude > 0.92f && _stickTouchId >= 0) controller.sprintHeld = true;
            }
            else if (_stickTouchId < 0 && !_sprintButtonDown)
            {
                controller.sprintHeld = false;
            }
        }

        bool _sprintButtonDown;

        // ---------------- OnGUI 绘制 ----------------
        GUIStyle _labelStyle;
        void OnGUI()
        {
            if (controller == null) return;
            if (_labelStyle == null)
            {
                _labelStyle = new GUIStyle(GUI.skin.label);
                _labelStyle.alignment = TextAnchor.MiddleCenter;
                _labelStyle.fontSize = Mathf.RoundToInt(30f * uiScale);
                _labelStyle.normal.textColor = Color.white;
            }

            // 摇杆盘
            DrawDisc(_stickCenter, stickRadius, new Color(1f, 1f, 1f, 0.10f));
            DrawRing(_stickCenter, stickRadius, new Color(1f, 1f, 1f, 0.45f), 3f * uiScale);

            Vector2 knobPos = _stickCenter + (_stickActive ? _stickValue * stickRadius : Vector2.zero);
            DrawDisc(knobPos, stickRadius * 0.42f, new Color(0.65f, 0.80f, 1f, 0.72f));

            if (!enableButtons) return;

            DrawButton(_fireRect,   "开火", new Color(1f, 0.55f, 0.25f, 0.28f), _fireHeld);
            DrawButton(_reloadRect, "换弹", new Color(0.5f, 0.7f, 1f, 0.25f), false);
            DrawButton(_jumpRect,   "跳跃", new Color(0.6f, 0.6f, 0.75f, 0.25f), false);
            DrawButton(_sprintRect, "冲刺", new Color(0.6f, 0.6f, 0.75f, 0.25f), false);
            DrawButton(_switchRect, "武器", new Color(0.7f, 0.5f, 1f, 0.25f), false);
            DrawButton(_prevRect,   "<",    new Color(0.7f, 0.5f, 1f, 0.22f), false);
        }

        void DrawButton(Rect r, string text, Color bg, bool active)
        {
            Color prev = GUI.color;
            GUI.color = active ? new Color(bg.r, bg.g, bg.b, Mathf.Min(1f, bg.a * 2.2f)) : bg;
            GUI.DrawTexture(r, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f,
                new Color(1, 1, 1, 1), 0f, r.width * 0.5f);
            GUI.color = prev;
            GUI.Label(r, text, _labelStyle);
        }

        static Texture2D _discTex;
        static void DrawDisc(Vector2 center, float radius, Color color)
        {
            if (_discTex == null) _discTex = BuildCircleTex(128);
            Color prev = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(new Rect(center.x - radius, center.y - radius, radius * 2f, radius * 2f), _discTex);
            GUI.color = prev;
        }

        static void DrawRing(Vector2 center, float radius, Color color, float thickness)
        {
            if (_discTex == null) _discTex = BuildCircleTex(128);
            // 简化：用一圈细线近似
            Color prev = GUI.color;
            GUI.color = color;
            DrawDisc(new Vector2(center.x, center.y - radius), thickness, color);
            DrawDisc(new Vector2(center.x, center.y + radius), thickness, color);
            DrawDisc(new Vector2(center.x - radius, center.y), thickness, color);
            DrawDisc(new Vector2(center.x + radius, center.y), thickness, color);
            GUI.color = prev;
        }

        static Texture2D BuildCircleTex(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            float r = size * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x + 0.5f - r, dy = y + 0.5f - r;
                    float d = Mathf.Sqrt(dx * dx + dy * dy) / r;
                    float a = Mathf.SmoothStep(1f, 0f, Mathf.Clamp01((d - 0.88f) / 0.12f));
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            tex.Apply();
            return tex;
        }
    }
}
