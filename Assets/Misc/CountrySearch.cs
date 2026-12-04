using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace GeoVfx
{
    // Country search: a dropdown in the top-right corner. Picking a country
    // rotates the globe so the country faces the camera with north up, and
    // zooms so the country's main territory fits on the screen.
    // Attach this to the same object as GlobeController ("Globe").
    sealed class CountrySearch : MonoBehaviour
    {
        #region Country table

        [Serializable]
        public struct Country
        {
            public string name;
            public float latMin, latMax; // degrees, + = north
            public float lonMin, lonMax; // degrees, + = east
        }

        // Bounding boxes of each country's main territory
        // (mainland only: no remote islands, Alaska, Hawaii, overseas regions)
        [SerializeField] Country[] _countries =
        {
            new Country { name = "대한민국", latMin = 33.1f, latMax = 38.6f, lonMin = 125.0f,  lonMax = 129.6f },
            new Country { name = "일본",     latMin = 30.9f, latMax = 45.6f, lonMin = 129.4f,  lonMax = 145.9f },
            new Country { name = "미국",     latMin = 24.5f, latMax = 49.4f, lonMin = -124.8f, lonMax = -66.9f },
            new Country { name = "인도",     latMin = 6.7f,  latMax = 35.5f, lonMin = 68.1f,   lonMax = 97.4f },
            new Country { name = "프랑스",   latMin = 41.3f, latMax = 51.1f, lonMin = -5.2f,   lonMax = 9.6f },
            new Country { name = "스페인",   latMin = 36.0f, latMax = 43.8f, lonMin = -9.3f,   lonMax = 4.3f },
        };

        #endregion

        #region Editable attributes

        [SerializeField] Camera _mainCamera = null;
        [SerializeField] CameraController _cameraController = null;
        [SerializeField] GlobeController _globe = null;
        [Tooltip("Optional. Its lat/lon calibration is reused so both agree.")]
        [SerializeField] GeoDataProbe _probe = null;
        [Tooltip("Optional. Found automatically.")]
        [SerializeField] Canvas _canvas = null;

        [Header("Framing")]
        [Tooltip("Globe radius in world units. 0 = read it from the SphereCollider.")]
        [SerializeField] float _globeRadius = 0;
        [Tooltip("> 1 leaves a margin around the country.")]
        [SerializeField] float _padding = 1.2f;
        [Tooltip("Only the north-south extent has to fit (east-west may overflow).")]
        [SerializeField] bool _fitVerticalOnly = false;

        [Header("Dropdown")]
        [SerializeField] string _placeholder = "국가 선택";
        [SerializeField] Vector2 _size = new Vector2(160, 32);
        [SerializeField] float _margin = 16;
        [SerializeField] int _fontSize = 15;

        #endregion

        #region Local variables

        Dropdown _dropdown;
        float _radius;

        #endregion

        #region Geometry

        Vector3 LatLonToLocal(float lat, float lon)
          => _probe != null ? _probe.LatLonToLocalDirection(lat, lon)
                            : GeoDataProbe.DefaultLatLonToDirection(lat, lon);

        public void Focus(int index)
        {
            if (index < 0 || index >= _countries.Length) return;
            var c = _countries[index];

            if (_dropdown != null)
            {
                _dropdown.SetValueWithoutNotify(index);
                _dropdown.captionText.text = c.name;
            }

            var latC = (c.latMin + c.latMax) / 2;
            var lonC = (c.lonMin + c.lonMax) / 2;

            // Country center and local "north" (computed numerically so the
            // probe's flip/offset calibration is respected)
            var center = LatLonToLocal(latC, lonC);
            var north = LatLonToLocal(latC + 0.5f, lonC) - LatLonToLocal(latC - 0.5f, lonC);
            north = Vector3.ProjectOnPlane(north, center).normalized;

            // The camera will look straight at the pivot (no tilt)
            _cameraController.ResetAngles();
            var pivotRot = _cameraController.PivotTargetRotation;
            var pivotPos = _cameraController.PivotPosition;
            var globeTr = _globe.transform;

            // Direction from the globe center toward the camera side
            var toPivot = pivotPos - globeTr.position;
            if (toPivot.sqrMagnitude < 1e-6f) toPivot = pivotRot * Vector3.back;
            toPivot.Normalize();
            var up = Vector3.ProjectOnPlane(pivotRot * Vector3.up, toPivot).normalized;

            // Globe rotation: center -> toward the camera, north -> screen up
            var rot = Quaternion.LookRotation(toPivot, up) *
                      Quaternion.Inverse(Quaternion.LookRotation(center, north));
            var parent = globeTr.parent;
            _globe.RotateTo(parent != null ? Quaternion.Inverse(parent.rotation) * rot : rot);

            // Camera distance: every point on the outline of the bounding box
            // must be inside the view frustum. In the pivot's space the camera
            // sits at (0, 0, -d) looking down +z.
            var tanV = Mathf.Tan(_mainCamera.fieldOfView * 0.5f * Mathf.Deg2Rad) / _padding;
            var tanH = tanV * _mainCamera.aspect;
            var invPivot = Quaternion.Inverse(pivotRot);
            var dist = 0f;

            const int steps = 16;
            for (var i = 0; i <= steps; i++)
            {
                var t = (float)i / steps;
                var lat = Mathf.Lerp(c.latMin, c.latMax, t);
                var lon = Mathf.Lerp(c.lonMin, c.lonMax, t);
                dist = Mathf.Max(dist, RequiredDistance(c.latMin, lon));
                dist = Mathf.Max(dist, RequiredDistance(c.latMax, lon));
                dist = Mathf.Max(dist, RequiredDistance(lat, c.lonMin));
                dist = Mathf.Max(dist, RequiredDistance(lat, c.lonMax));
            }

            _cameraController.SetDistance(dist);

            float RequiredDistance(float lat, float lon)
            {
                var p = globeTr.position + rot * LatLonToLocal(lat, lon) * _radius;
                var v = invPivot * (p - pivotPos);
                var d = Mathf.Abs(v.y) / tanV;
                if (!_fitVerticalOnly) d = Mathf.Max(d, Mathf.Abs(v.x) / tanH);
                return d - v.z;
            }
        }

        float DetectRadius()
        {
            if (_globeRadius > 0) return _globeRadius;
            var sphere = _globe.GetComponentInChildren<SphereCollider>();
            if (sphere == null) return 1;
            var s = sphere.transform.lossyScale;
            return sphere.radius * Mathf.Max(s.x, Mathf.Max(s.y, s.z));
        }

        #endregion

        #region Dropdown UI

        void BuildDropdown()
        {
            var font = Font.CreateDynamicFontFromOSFont(
              new[] { "Apple SD Gothic Neo", "AppleGothic", "Malgun Gothic",
                      "Noto Sans CJK KR", "Noto Sans KR", "Arial" }, _fontSize);

            var go = DefaultControls.CreateDropdown(new DefaultControls.Resources());
            go.name = "Country Search";
            go.transform.SetParent(_canvas.transform, false);
            go.transform.SetAsLastSibling(); // above the full-screen drag area

            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = rt.pivot = Vector2.one; // top-right
            rt.anchoredPosition = new Vector2(-_margin, -_margin);
            rt.sizeDelta = _size;

            _dropdown = go.GetComponent<Dropdown>();
            go.GetComponent<Image>().color = new Color(0.1f, 0.1f, 0.1f, 0.85f);

            foreach (var text in go.GetComponentsInChildren<Text>(true))
            {
                text.font = font;
                text.fontSize = _fontSize;
                text.color = Color.white;
            }

            // Arrow: the default control has no sprite for it; use a glyph
            var arrow = go.transform.Find("Arrow");
            if (arrow != null)
            {
                DestroyImmediate(arrow.GetComponent<Image>());
                var glyph = arrow.gameObject.AddComponent<Text>();
                glyph.font = font;
                glyph.fontSize = _fontSize - 4;
                glyph.alignment = TextAnchor.MiddleCenter;
                glyph.color = Color.white;
                glyph.text = "▼";
            }

            // List: tall enough for every option, no scrollbar
            var template = _dropdown.template;
            template.GetComponent<Image>().color = new Color(0.08f, 0.08f, 0.08f, 0.95f);
            var scroll = template.GetComponent<ScrollRect>();
            if (scroll.verticalScrollbar != null)
            {
                DestroyImmediate(scroll.verticalScrollbar.gameObject);
                scroll.verticalScrollbar = null;
            }
            scroll.viewport.sizeDelta = Vector2.zero;

            const float itemHeight = 28;
            var item = (RectTransform)_dropdown.itemText.transform.parent;
            item.sizeDelta = new Vector2(item.sizeDelta.x, itemHeight);
            scroll.content.sizeDelta = new Vector2(scroll.content.sizeDelta.x, itemHeight);
            template.sizeDelta = new Vector2(template.sizeDelta.x,
                                             itemHeight * _countries.Length + 8);

            var toggle = item.GetComponent<Toggle>();
            var colors = toggle.colors;
            colors.normalColor = new Color(1, 1, 1, 0);
            colors.highlightedColor = new Color(0.35f, 0.55f, 0.95f, 0.6f);
            colors.pressedColor = new Color(0.35f, 0.55f, 0.95f, 0.9f);
            colors.selectedColor = new Color(1, 1, 1, 0.08f);
            toggle.colors = colors;
            ((Image)toggle.targetGraphic).color = Color.white;

            var check = (Image)toggle.graphic;
            check.color = new Color(0.35f, 0.55f, 0.95f);
            check.rectTransform.sizeDelta = new Vector2(4, 14);

            // Options
            _dropdown.ClearOptions();
            foreach (var c in _countries)
                _dropdown.options.Add(new Dropdown.OptionData(c.name));
            _dropdown.captionText.text = _placeholder;
        }

        // onValueChanged doesn't fire when the same country is picked again,
        // so hook the clicks on the list items (rebuilt each time it opens).
        void HookListItems()
        {
            var list = _dropdown.transform.Find("Dropdown List");
            if (list == null) return;

            foreach (var toggle in list.GetComponentsInChildren<Toggle>())
            {
                if (toggle.GetComponent<EventTrigger>() != null) continue;
                var trigger = toggle.gameObject.AddComponent<EventTrigger>();
                AddTrigger(trigger, EventTriggerType.PointerClick, toggle.transform);
                AddTrigger(trigger, EventTriggerType.Submit, toggle.transform);
            }
        }

        void AddTrigger(EventTrigger trigger, EventTriggerType type, Transform item)
        {
            var entry = new EventTrigger.Entry { eventID = type };
            // Sibling 0 is the (inactive) item template
            entry.callback.AddListener(_ => Focus(item.GetSiblingIndex() - 1));
            trigger.triggers.Add(entry);
        }

        #endregion

        #region MonoBehaviour implementation

        void Start()
        {
            if (_canvas == null) _canvas = FindFirstObjectByType<Canvas>();
            if (_globe == null) _globe = GetComponent<GlobeController>();
            if (_cameraController == null)
                _cameraController = FindFirstObjectByType<CameraController>();
            if (_mainCamera == null) _mainCamera = Camera.main;
            if (_probe == null) _probe = GetComponent<GeoDataProbe>();

            if (_mainCamera == null || _cameraController == null ||
                _globe == null || _canvas == null)
            {
                Debug.LogWarning("CountrySearch: some references are missing.");
                enabled = false;
                return;
            }

            _radius = DetectRadius();
            BuildDropdown();
        }

        void LateUpdate() => HookListItems();

        #endregion
    }
}
