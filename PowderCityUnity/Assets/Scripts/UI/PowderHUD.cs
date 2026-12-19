// PowderHUD —— 极简触屏 HUD（OnGUI，不依赖 UGUI 资源）
// 顶部：准星；左上：当前武器 / 弹药 / 帧率；右上：粉尘浓度
using UnityEngine;

namespace PowderCity
{
    public class PowderHUD : MonoBehaviour
    {
        public WeaponSystem weapons;
        public FirstPersonController controller;

        GUIStyle _styleSmall, _styleBig;
        Texture2D _white;

        void Awake()
        {
            if (weapons == null) weapons = FindObjectOfType<WeaponSystem>();
            if (controller == null) controller = FindObjectOfType<FirstPersonController>();
        }

        void EnsureStyles()
        {
            if (_styleSmall != null) return;
            _styleSmall = new GUIStyle(GUI.skin.label);
            _styleSmall.fontSize = Mathf.RoundToInt(22f * (Screen.width / 1080f));
            _styleSmall.normal.textColor = Color.white;
            _styleBig = new GUIStyle(_styleSmall);
            _styleBig.fontSize = Mathf.RoundToInt(40f * (Screen.width / 1080f));
            _styleBig.fontStyle = FontStyle.Bold;
            _white = Texture2D.whiteTexture;
        }

        void OnGUI()
        {
            EnsureStyles();
            if (weapons == null) return;

            float sx = Screen.width / 1080f;

            // 准星（带实时扩散）
            float cx = Screen.width * 0.5f, cy = Screen.height * 0.5f;
            float s = 8f * sx * weapons.crosshairSpread;
            float len = 12f * sx, th = 2.5f * sx;
            Color prev = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, 0.85f);
            GUI.DrawTexture(new Rect(cx - s - len, cy - th * 0.5f, len, th), _white);
            GUI.DrawTexture(new Rect(cx + s, cy - th * 0.5f, len, th), _white);
            GUI.DrawTexture(new Rect(cx - th * 0.5f, cy - s - len, th, len), _white);
            GUI.DrawTexture(new Rect(cx - th * 0.5f, cy + s, th, len), _white);
            GUI.color = prev;

            // 左上角武器 / 弹药
            var w = weapons.Current;
            if (w != null)
            {
                string ammoStr;
                if (w.fireMode == WeaponFireMode.Melee) ammoStr = "∞";
                else if (weapons.reloading) ammoStr = string.Format("换弹 {0:0.0}s", Mathf.Max(0f, weapons.reloadRemaining));
                else ammoStr = string.Format("{0} / {1}", weapons.CurrentAmmo, w.magazineSize);

                GUI.Label(new Rect(30f * sx, 24f * sx, 500f * sx, 40f * sx), w.displayName + "  [" + (weapons.currentIndex + 1) + "/" + weapons.weapons.Count + "]", _styleSmall);
                GUI.Label(new Rect(30f * sx, 62f * sx, 500f * sx, 56f * sx), ammoStr, _styleBig);
            }

            // 右上角粉尘浓度 / 帧率
            float dust = PowderManager.Instance != null ? PowderManager.Instance.worldDustMask : 0f;
            string info = string.Format("FPS {0:0}   粉尘 {1:0}%",
                MobilePerformanceManager.Instance != null ? MobilePerformanceManager.Instance.FpsEstimate : 1f / Mathf.Max(0.001f, Time.smoothDeltaTime),
                dust * 100f);
            var right = new GUIStyle(_styleSmall);
            right.alignment = TextAnchor.UpperRight;
            GUI.Label(new Rect(Screen.width - 530f * sx, 24f * sx, 500f * sx, 40f * sx), info, right);

            // 粉尘遮罩：屏幕边缘灰白雾气
            if (dust > 0.02f)
            {
                float a = Mathf.Clamp01(dust) * 0.55f;
                Color c = new Color(0.72f, 0.70f, 0.66f, a);
                prev = GUI.color;
                GUI.color = c;
                float band = Screen.height * 0.16f;
                GUI.DrawTexture(new Rect(0, 0, Screen.width, band), _white);
                GUI.DrawTexture(new Rect(0, Screen.height - band, Screen.width, band), _white);
                GUI.DrawTexture(new Rect(0, 0, Screen.width * 0.10f, Screen.height), _white);
                GUI.DrawTexture(new Rect(Screen.width * 0.90f, 0, Screen.width * 0.10f, Screen.height), _white);
                GUI.color = prev;
            }
        }
    }
}
