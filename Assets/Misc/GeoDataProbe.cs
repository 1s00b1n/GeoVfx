using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace GeoVfx
{
    // Click on the globe to read the data value at that location.
    // Attach this to the same object as GlobeController ("Globe").
    sealed class GeoDataProbe : MonoBehaviour
    {
        #region Editable attributes

        [SerializeField] Camera _mainCamera = null;
        [SerializeField] GeoData _data = null;

        [Header("Display")]
        [SerializeField] string _label = "Population";
        [SerializeField] string _unit = "people";
        [SerializeField] string _format = "N0";
        [SerializeField] float _scale = 1;
        [SerializeField] float _offset = 0;

        [Header("Click detection")]
        [SerializeField] float _clickTolerance = 5; // pixels

        [Header("Calibration (adjust if the lat/lon shown is wrong)")]
        [SerializeField] float _longitudeOffset = 0;
        [SerializeField] bool _flipLongitude = false;
        [SerializeField] bool _flipLatitude = false;

        #endregion

        #region Local variables

        float[] _grid;          // dense lookup table (NaN = no data)
        Vector2 _downPosition;
        Vector2 _resultScreenPos;
        string _resultText;
        GUIStyle _style;

        #endregion

        #region Lookup table

        void BuildGrid()
        {
            var w = _data.Width;
            var h = _data.Height;

            _grid = new float[w * h];
            for (var i = 0; i < _grid.Length; i++) _grid[i] = float.NaN;

            foreach (var p in _data.Points)
            {
                var ix = Mathf.Clamp(Mathf.RoundToInt(p.x * w), 0, w - 1);
                var iy = Mathf.Clamp(Mathf.RoundToInt(p.y * h), 0, h - 1);
                _grid[iy * w + ix] = p.z;
            }
        }

        float Sample(float u, float v)
        {
            var w = _data.Width;
            var h = _data.Height;
            var ix = Mathf.Clamp(Mathf.FloorToInt(u * w), 0, w - 1);
            var iy = Mathf.Clamp(Mathf.FloorToInt(v * h), 0, h - 1);
            return _grid[iy * w + ix];
        }

        #endregion

        #region Coordinate conversion

        // Latitude / longitude (degrees) -> unit direction in the globe's
        // local space, without any calibration.
        public static Vector3 DefaultLatLonToDirection(float lat, float lon)
        {
            lat *= Mathf.Deg2Rad;
            lon *= Mathf.Deg2Rad;
            var c = Mathf.Cos(lat);
            return new Vector3(c * Mathf.Cos(lon), Mathf.Sin(lat), c * Mathf.Sin(lon));
        }

        // Same, with this probe's calibration applied (the exact inverse of
        // the conversion done in Probe()).
        public Vector3 LatLonToLocalDirection(float lat, float lon)
        {
            lon -= _longitudeOffset;
            if (_flipLongitude) lon = -lon;
            if (_flipLatitude) lat = -lat;
            return DefaultLatLonToDirection(lat, lon);
        }

        #endregion

        #region Probe

        // True when the cursor is over a UI control (dropdown, button...).
        // The full-screen drag area has no Selectable, so it doesn't count.
        static bool IsPointerOverControl()
        {
            var es = EventSystem.current;
            if (es == null) return false;
            var data = new PointerEventData(es) { position = Input.mousePosition };
            var hits = new System.Collections.Generic.List<RaycastResult>();
            es.RaycastAll(data, hits);
            return hits.Count > 0 &&
                   hits[0].gameObject.GetComponentInParent<Selectable>() != null;
        }

        void Probe()
        {
            var ray = _mainCamera.ScreenPointToRay(Input.mousePosition);
            if (!Physics.Raycast(ray, out var hit))
            {
                Debug.Log("GeoDataProbe: the ray hit nothing (no collider under the cursor).");
                _resultText = null;
                return;
            }
            if (!hit.transform.IsChildOf(transform))
            {
                Debug.Log($"GeoDataProbe: hit '{hit.transform.name}', which is not a child of '{name}'.");
                _resultText = null;
                return;
            }

            // Hit point -> direction in the globe's local space
            var dir = transform.InverseTransformPoint(hit.point).normalized;

            // Direction -> latitude / longitude (degrees)
            var lat = Mathf.Asin(Mathf.Clamp(dir.y, -1, 1)) * Mathf.Rad2Deg;
            var lon = Mathf.Atan2(dir.z, dir.x) * Mathf.Rad2Deg; // matches VFX Graph's Spherical to Rectangular

            if (_flipLatitude) lat = -lat;
            if (_flipLongitude) lon = -lon;
            lon = Mathf.Repeat(lon + _longitudeOffset + 180, 360) - 180;

            // Lat/lon -> map UV (the data's row 0 is the north pole)
            var u = (lon + 180) / 360;
            var v = (90 - lat) / 180;

            var value = Sample(u, v);

            var latText = $"{Mathf.Abs(lat):F2}°{(lat >= 0 ? "N" : "S")}";
            var lonText = $"{Mathf.Abs(lon):F2}°{(lon >= 0 ? "E" : "W")}";

            var valueText = float.IsNaN(value)
              ? "No data"
              : $"{(value * _scale + _offset).ToString(_format)} {_unit}";

            _resultText = $"{latText}, {lonText}\n{_label}: {valueText}";
            _resultScreenPos = Input.mousePosition;
            Debug.Log($"GeoDataProbe: {_resultText.Replace('\n', ' ')}");
        }

        #endregion

        #region MonoBehaviour implementation

        void Start()
        {
            if (_data == null || _mainCamera == null)
            {
                Debug.LogWarning("GeoDataProbe: Camera or Data is not assigned.");
                enabled = false;
                return;
            }
            if (_data.Width <= 0 || _data.Height <= 0)
            {
                Debug.LogError("GeoDataProbe: the GeoData has no map size. " +
                  "Right-click the .geodata asset and choose Reimport.");
                enabled = false;
                return;
            }
            BuildGrid();
            Debug.Log($"GeoDataProbe: ready ({_data.Width}x{_data.Height}, " +
                      $"{_data.Points.Length} points)");
        }

        void Update()
        {
            // Hide the result when the user starts any mouse interaction
            if (Input.GetMouseButtonDown(0))
            {
                _downPosition = Input.mousePosition;
                _resultText = null;
            }
            if (Input.GetMouseButtonDown(1)) _resultText = null;
            if (Input.mouseScrollDelta.y != 0) _resultText = null;

            // A click = left button released without dragging
            if (Input.GetMouseButtonUp(0))
            {
                var moved = ((Vector2)Input.mousePosition - _downPosition).magnitude;
                if (IsPointerOverControl()) _resultText = null;
                else if (moved <= _clickTolerance) Probe();
                else Debug.Log($"GeoDataProbe: ignored (treated as a drag, moved {moved:F0}px).");
            }
        }

        void OnGUI()
        {
            if (string.IsNullOrEmpty(_resultText)) return;

            if (_style == null)
            {
                _style = new GUIStyle(GUI.skin.box);
                _style.fontSize = 16;
                _style.alignment = TextAnchor.MiddleLeft;
                _style.padding = new RectOffset(12, 12, 8, 8);
            }

            var size = _style.CalcSize(new GUIContent(_resultText));
            var x = Mathf.Min(_resultScreenPos.x + 16, Screen.width - size.x - 4);
            var y = Mathf.Min(Screen.height - _resultScreenPos.y + 16,
                            Screen.height - size.y - 4);

            GUI.Box(new Rect(x, y, size.x, size.y), _resultText, _style);
        }

        #endregion
    }
}