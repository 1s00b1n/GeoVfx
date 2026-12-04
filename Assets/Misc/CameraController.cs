using UnityEngine;
using UnityEngine.EventSystems;
using Unity.Mathematics;
using Klak.Math;
using static Unity.Mathematics.math;
using static Unity.Mathematics.quaternion;

namespace GeoVfx
{
    sealed class CameraController : MonoBehaviour
    {
        #region Editable attributes

        [SerializeField] float _minDistance = 1;         // mouse wheel limit
        [SerializeField] float _minFocusDistance = 0.1f; // SetDistance limit

        #endregion

        #region Local variables

        float3 _cameraAngles;
        float _cameraDistance;

        #endregion

        #region Public methods (used by CountrySearch)

        // Rotation the camera pivot is heading to (world space)
        public Quaternion PivotTargetRotation
        {
            get
            {
                var pivot = transform.parent;
                var local = (Quaternion)EulerZXY(_cameraAngles);
                return pivot.parent != null ? pivot.parent.rotation * local : local;
            }
        }

        public Vector3 PivotPosition => transform.parent.position;

        // Look straight at the pivot (no tilt)
        public void ResetAngles() => _cameraAngles = float3(0);

        // Smoothly move the camera to the given distance from the pivot
        public void SetDistance(float distance)
          => _cameraDistance = Mathf.Max(_minFocusDistance, distance);

        #endregion

        #region UI event callbacks

        public void OnDrag(BaseEventData baseData)
        {
            var data = (PointerEventData)baseData;
            if (data.button != PointerEventData.InputButton.Right) return;

            data.Use();

            // Camera angle adjustment by right mouse drag
            var d_angle = float2(data.delta).yx * float2(-1, 1) * 0.002f;
            _cameraAngles.xy = clamp(_cameraAngles.xy + d_angle, -1, 1);
        }

        #endregion

        #region MonoBehaviour implementation

        void Start()
        {
            // Initial camera angels
            _cameraAngles = radians(transform.parent.localRotation.eulerAngles);
            _cameraAngles = (_cameraAngles + PI) % (2 * PI) - PI;

            // Initial camera distance
            _cameraDistance = -transform.localPosition.z;
        }

        void Update()
        {
            // Camera pivot rotation
            var pivot = transform.parent;
            var target = EulerZXY(_cameraAngles);
            pivot.localRotation = ExpTween.Step(pivot.localRotation, target, 12);

            // Mouse wheel (camera distance)
            var d_dist = Input.mouseScrollDelta.y * -0.8f;
            // (a focus may have brought the camera closer than _minDistance:
            // don't snap back, just stop zooming in further)
            var minDist = Mathf.Min(_minDistance, _cameraDistance);
            _cameraDistance = Mathf.Max(minDist, _cameraDistance + d_dist);

            var z = transform.localPosition.z;
            z = ExpTween.Step(z, -_cameraDistance, 12);

            transform.localPosition = new Vector3(0, 0, z);
        }

        #endregion
    }
}
