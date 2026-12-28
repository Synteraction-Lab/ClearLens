using System.Collections.Generic;
using UnityEngine;

namespace DarkPattern.Scenarios
{
    /// <summary>
    /// Lightweight runner that plays ScenarioSequence timelines, works in play mode and edit mode.
    /// </summary>
    [ExecuteAlways]
    public class ScenarioSequenceRunner : MonoBehaviour
    {
        public class ActiveSequence
        {
            public ScenarioSequence sequence;
            public ScenarioContext context;
            public bool loop;
            public int index;
            public double nextTime;
            public bool stopped;
        }

        public class SequenceHandle
        {
            private readonly ActiveSequence _active;

            internal SequenceHandle(ActiveSequence active)
            {
                _active = active;
            }

            public void Stop()
            {
                if (_active != null) _active.stopped = true;
            }
        }

        private static ScenarioSequenceRunner _instance;
        private static readonly List<ActiveSequence> _active = new List<ActiveSequence>();

        private void Update()
        {
            double now = ScenarioPlaybackClock.Now;

            for (int i = _active.Count - 1; i >= 0; i--)
            {
                var seq = _active[i];
                if (seq.stopped || seq.sequence == null || seq.context == null)
                {
                    _active.RemoveAt(i);
                    continue;
                }

                if (now >= seq.nextTime)
                {
                    if (seq.index >= seq.sequence.Steps.Count)
                    {
                        if (seq.loop)
                        {
                            seq.index = 0;
                        }
                        else
                        {
                            _active.RemoveAt(i);
                            continue;
                        }
                    }

                    if (seq.index < seq.sequence.Steps.Count)
                    {
                        var step = seq.sequence.Steps[seq.index];
                        seq.index++;
                        seq.nextTime = now + step.delaySeconds;

                        step.action?.Invoke(seq.context);
                    }
                }
            }
        }

        public static SequenceHandle Run(ScenarioSequence sequence, ScenarioContext context, bool loop = false)
        {
            if (sequence == null || context == null) return null;
            EnsureInstance();

            var active = new ActiveSequence
            {
                sequence = sequence,
                context = context,
                loop = loop,
                index = 0,
                nextTime = ScenarioPlaybackClock.Now
            };

            _active.Add(active);
            return new SequenceHandle(active);
        }

        public static int ActiveCount => _active.Count;

        public static void StopAll()
        {
            _active.Clear();
        }

        private static void EnsureInstance()
        {
            if (_instance != null) return;

            var go = GameObject.Find(nameof(ScenarioSequenceRunner));
            if (!go)
            {
                go = new GameObject(nameof(ScenarioSequenceRunner));
                go.hideFlags = HideFlags.HideAndDontSave;
            }

            _instance = go.GetComponent<ScenarioSequenceRunner>();
            if (_instance == null)
            {
                _instance = go.AddComponent<ScenarioSequenceRunner>();
            }
        }
    }
}
