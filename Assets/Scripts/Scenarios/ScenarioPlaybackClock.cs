using UnityEngine;

namespace DarkPattern.Scenarios
{
    /// <summary>Native time in gameplay, opt-in deterministic time for editor recordings.</summary>
    public static class ScenarioPlaybackClock
    {
#if UNITY_EDITOR
        public static bool Recording { get; private set; }
        private static double _now;
        private static float _delta;
        public static void SetRecordingFrame(double seconds, float delta) { Recording = true; _now = seconds + 100; _delta = delta; }
        public static void EndRecording() { Recording = false; }
#endif
        public static double Now {
            get {
#if UNITY_EDITOR
                if (Recording) return _now;
#endif
                return Time.realtimeSinceStartupAsDouble;
            }
        }
        public static float Delta {
            get {
#if UNITY_EDITOR
                if (Recording) return _delta;
#endif
                return Time.deltaTime;
            }
        }
        public static float ScaledTime {
            get {
#if UNITY_EDITOR
                if (Recording) return (float)_now;
#endif
                return Time.time;
            }
        }
        public static System.Collections.IEnumerator WaitForSecondsRealtime(float seconds)
        {
#if UNITY_EDITOR
            if (Recording)
            {
                yield return WaitForSeconds(seconds);
                yield break;
            }
#endif
            yield return new UnityEngine.WaitForSecondsRealtime(seconds);
        }
        public static System.Collections.IEnumerator WaitForSeconds(float seconds)
        {
#if UNITY_EDITOR
            if (Recording)
            {
                double until = Now + seconds;
                while (Now < until) yield return null;
                yield break;
            }
#endif
            yield return new UnityEngine.WaitForSeconds(seconds);
        }
        public static float UnscaledDelta {
            get {
#if UNITY_EDITOR
                if (Recording) return _delta;
#endif
                return Time.unscaledDeltaTime;
            }
        }
    }
}
