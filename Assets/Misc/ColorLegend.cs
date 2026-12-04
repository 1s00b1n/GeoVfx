using UnityEngine;
using UnityEngine.UI;

namespace GeoVfx
{
    // Color legend in the top-left corner: a vertical gradient bar with tick
    // labels. The colors follow the Population VFX graph:
    //   x   = population / 50000          (0 .. 100)
    //   hue = remap(x, 0..100 -> 0.6..0)  (clamped: blue -> red)
    // Attach this to any object in the scene (e.g. "Globe").
    sealed class ColorLegend : MonoBehaviour
    {
        #region Editable attributes

        [SerializeField] Canvas _canvas = null; // optional: found automatically

        [Header("Range")]
        [SerializeField] float _maxValue = 5000000; // value shown at the top
        [SerializeField] int _tickCount = 5;        // number of intervals
        [SerializeField] string _suffix = "M";
        [SerializeField] float _labelDivider = 1000000;

        [Header("Colors (match the VFX graph)")]
        [SerializeField] float _hueBottom = 0.6f;
        [SerializeField] float _hueTop = 0;
        [SerializeField, Range(0, 1)] float _saturation = 0.5f;
        [SerializeField, Range(0, 1)] float _brightness = 1;

        [Header("Layout")]
        [SerializeField] Vector2 _barSize = new Vector2(26, 280);
        [SerializeField] float _margin = 16;
        [SerializeField] float _tickLength = 6;
        [SerializeField] int _fontSize = 16;

        #endregion

        #region Build

        Texture2D MakeGradient()
        {
            const int height = 256;
            var tex = new Texture2D(1, height, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            for (var i = 0; i < height; i++)
            {
                var t = (float)i / (height - 1); // 0 = bottom, 1 = top
                var hue = Mathf.Lerp(_hueBottom, _hueTop, t);
                tex.SetPixel(0, i, Color.HSVToRGB(hue, _saturation, _brightness));
            }
            tex.Apply();
            return tex;
        }

        RectTransform NewRect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0, 1); // top-left
            rt.pivot = new Vector2(0, 0.5f);
            return rt;
        }

        void Build()
        {
            var font = Font.CreateDynamicFontFromOSFont(
              new[] { "Helvetica Neue", "Arial", "Apple SD Gothic Neo" }, _fontSize);

            // Root (top-left corner)
            var root = NewRect("Color Legend", _canvas.transform);
            root.pivot = new Vector2(0, 1);
            root.anchoredPosition = new Vector2(_margin, -_margin);
            root.sizeDelta = new Vector2(_barSize.x + 80, _barSize.y + _fontSize);

            var top = -_fontSize * 0.5f; // leave room for the top label

            // Gradient bar
            var bar = NewRect("Bar", root);
            bar.pivot = new Vector2(0, 1);
            bar.anchoredPosition = new Vector2(0, top);
            bar.sizeDelta = _barSize;
            var img = bar.gameObject.AddComponent<RawImage>();
            img.texture = MakeGradient();
            img.raycastTarget = false;

            // Ticks and labels
            for (var i = 0; i <= _tickCount; i++)
            {
                var t = (float)i / _tickCount;
                var y = top - _barSize.y * (1 - t);

                var tick = NewRect("Tick", root);
                tick.anchoredPosition = new Vector2(_barSize.x, y);
                tick.sizeDelta = new Vector2(_tickLength, 2);
                var tickImg = tick.gameObject.AddComponent<Image>();
                tickImg.color = Color.white;
                tickImg.raycastTarget = false;

                var value = _maxValue * t / _labelDivider;
                var text = i == 0 ? "0" : $"{value:0.#}{_suffix}";
                if (i == _tickCount) text = "≥ " + text;

                var label = NewRect("Label", root);
                label.anchoredPosition = new Vector2(_barSize.x + _tickLength + 4, y);
                label.sizeDelta = new Vector2(80, _fontSize + 6);
                var txt = label.gameObject.AddComponent<Text>();
                txt.font = font;
                txt.fontSize = _fontSize;
                txt.fontStyle = FontStyle.Bold;
                txt.alignment = TextAnchor.MiddleLeft;
                txt.color = Color.white;
                txt.text = text;
                txt.raycastTarget = false;
                var shadow = label.gameObject.AddComponent<Shadow>();
                shadow.effectColor = new Color(0, 0, 0, 0.8f);
            }
        }

        #endregion

        #region MonoBehaviour implementation

        void Start()
        {
            if (_canvas == null) _canvas = FindFirstObjectByType<Canvas>();
            if (_canvas == null)
            {
                Debug.LogWarning("ColorLegend: no Canvas in the scene.");
                enabled = false;
                return;
            }
            Build();
        }

        #endregion
    }
}
