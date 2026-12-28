using System.Collections;
using UnityEngine;

namespace DarkPattern.XR
{
    public enum AccessibilityHeightOverrideMode
    {
        Off,
        OverrideTo1p7m
    }

    [DisallowMultipleComponent]
    public sealed class AccessibilityHeightOverride : MonoBehaviour
    {
        private const float DefaultTargetStandingHeight = 1.7f;
        private const float DefaultMaxOffset = 0.4f;
        private const float MinValidHeadHeight = 0.1f;
        private const int StartupCalibrationFrames = 120;

        [Header("Accessibility Height")]
        [SerializeField] private AccessibilityHeightOverrideMode _mode = AccessibilityHeightOverrideMode.Off;
        [SerializeField] private float _targetStandingHeight = DefaultTargetStandingHeight;
        [SerializeField] private float _maxOffset = DefaultMaxOffset;
        [SerializeField] private Transform _trackingSpace;
        [SerializeField] private Transform _centerEyeAnchor;

        [Header("Runtime Debug")]
        [SerializeField] private float _lastSampledHeadHeight;
        [SerializeField] private float _appliedOffset;
        [SerializeField] private bool _hasCalibration;

        private Coroutine _startupCalibration;

        public AccessibilityHeightOverrideMode Mode => _mode;
        public float TargetStandingHeight => _targetStandingHeight;
        public float MaxOffset => _maxOffset;
        public float LastSampledHeadHeight => _lastSampledHeadHeight;
        public float CurrentAppliedOffset => _appliedOffset;
        public bool HasCalibration => _hasCalibration;

        private void Awake()
        {
            ResolveReferences();
        }

        private void OnEnable()
        {
            ResolveReferences();

            if (!Application.isPlaying)
            {
                return;
            }

            if (_mode == AccessibilityHeightOverrideMode.OverrideTo1p7m)
            {
                if (_hasCalibration)
                {
                    ApplyOffsetInternal(CalculateOffset(_lastSampledHeadHeight));
                }
                else
                {
                    StartStartupCalibration();
                }
            }
            else
            {
                ApplyOffsetInternal(0f);
            }
        }

        private void OnDisable()
        {
            if (_startupCalibration != null)
            {
                StopCoroutine(_startupCalibration);
                _startupCalibration = null;
            }
        }

        private void OnValidate()
        {
            _targetStandingHeight = Mathf.Max(DefaultTargetStandingHeight, _targetStandingHeight);
            _maxOffset = Mathf.Clamp(_maxOffset, 0f, 1f);
        }

        [ContextMenu("Calibrate Override To 1.7m")]
        private void CalibrateAndEnableOverrideFromContextMenu()
        {
            CalibrateAndEnableOverride();
        }

        public bool CalibrateAndEnableOverride()
        {
            _mode = AccessibilityHeightOverrideMode.OverrideTo1p7m;
            return CalibrateAndApply();
        }

        [ContextMenu("Turn Off Accessibility Height Override")]
        private void TurnOffOverrideFromContextMenu()
        {
            TurnOffOverride();
        }

        public void TurnOffOverride()
        {
            SetMode(AccessibilityHeightOverrideMode.Off);
        }

        public void SetMode(AccessibilityHeightOverrideMode mode)
        {
            _mode = mode;

            if (!Application.isPlaying)
            {
                return;
            }

            if (_mode == AccessibilityHeightOverrideMode.Off)
            {
                ApplyOffsetInternal(0f);
                return;
            }

            if (_hasCalibration)
            {
                ApplyOffsetInternal(CalculateOffset(_lastSampledHeadHeight));
                return;
            }

            StartStartupCalibration();
        }

        public bool CalibrateAndApply()
        {
            ResolveReferences();
            if (!TryGetCurrentHeadHeight(out float sampledHeadHeight))
            {
                return false;
            }

            _lastSampledHeadHeight = sampledHeadHeight;
            _hasCalibration = true;

            float targetOffset = _mode == AccessibilityHeightOverrideMode.OverrideTo1p7m
                ? CalculateOffset(sampledHeadHeight)
                : 0f;

            ApplyOffsetInternal(targetOffset);
            return true;
        }

        public bool TryGetCurrentHeadHeight(out float headHeight)
        {
            ResolveReferences();
            if (_centerEyeAnchor == null)
            {
                headHeight = 0f;
                return false;
            }

            headHeight = _centerEyeAnchor.localPosition.y;
            return headHeight >= MinValidHeadHeight;
        }

        private void ResolveReferences()
        {
            if (_trackingSpace == null)
            {
                Transform candidate = transform.Find("TrackingSpace");
                if (candidate != null)
                {
                    _trackingSpace = candidate;
                }
            }

            if (_trackingSpace != null && _centerEyeAnchor == null)
            {
                Transform candidate = _trackingSpace.Find("CenterEyeAnchor");
                if (candidate != null)
                {
                    _centerEyeAnchor = candidate;
                }
            }
        }

        private void StartStartupCalibration()
        {
            if (_startupCalibration != null)
            {
                StopCoroutine(_startupCalibration);
            }

            _startupCalibration = StartCoroutine(CalibrateWhenTrackingReady());
        }

        private IEnumerator CalibrateWhenTrackingReady()
        {
            for (int i = 0; i < StartupCalibrationFrames; i++)
            {
                if (CalibrateAndApply())
                {
                    _startupCalibration = null;
                    yield break;
                }

                yield return null;
            }

            _startupCalibration = null;
            Debug.LogWarning("AccessibilityHeightOverride: Unable to sample a valid head height for calibration.");
        }

        private float CalculateOffset(float sampledHeadHeight)
        {
            return Mathf.Clamp(_targetStandingHeight - sampledHeadHeight, 0f, _maxOffset);
        }

        private void ApplyOffsetInternal(float newOffset)
        {
            if (Mathf.Approximately(newOffset, _appliedOffset))
            {
                return;
            }

            Transform offsetTarget = _trackingSpace != null ? _trackingSpace : transform;
            Vector3 localPosition = offsetTarget.localPosition;
            localPosition.y = localPosition.y - _appliedOffset + newOffset;
            offsetTarget.localPosition = localPosition;
            _appliedOffset = newOffset;
        }
    }
}
