using System;
using System.Collections.Generic;
using UnityEngine;

namespace Gui.Combat
{
    // Pre-rendered neural voice clips only. No system TTS, runtime model or network.
    public sealed class AdjutantVoice : IDisposable
    {
        public const string ResourcePath = "UI/Adjutant/Voice/";
        private readonly AudioSource _source;
        private readonly Dictionary<string, AudioClip> _clips = new();
        private readonly Queue<AudioClip> _pending = new();
        private bool _enabled;
        public int PendingCount => _pending.Count;
        public bool IsPlaying => _source != null && _source.isPlaying;
        public AudioClip CurrentClip => _source != null ? _source.clip : null;
        public AdjutantVoice(GameObject owner)
        {
            _source = owner.AddComponent<AudioSource>();
            _source.playOnAwake = false; _source.loop = false;
            _source.spatialBlend = 0; _source.priority = 16;
        }
        public void SetEnabled(bool enabled)
        {
            _enabled = enabled;
            if (!enabled) Stop();
        }
        public void Tick(float volume)
        {
            if (_source == null) return;
            _source.volume = Mathf.Clamp01(volume) * .9f;
            if (_enabled && !_source.isPlaying && _pending.Count > 0)
            {
                _source.clip = _pending.Dequeue(); _source.Play();
            }
        }
        public float Speak(params string[] keys)
        {
            if (!_enabled || _source == null || keys == null) return 0;
            var sequence = new List<AudioClip>(); float duration = 0;
            foreach (var key in keys)
            {
                if (string.IsNullOrEmpty(key)) continue;
                if (!_clips.TryGetValue(key, out var clip))
                {
                    clip = Resources.Load<AudioClip>(ResourcePath + key);
                    if (clip == null) { Debug.LogWarning("Missing adjutant voice clip: " + key); return 0; }
                    _clips.Add(key, clip);
                }
                sequence.Add(clip); duration += clip.length;
            }
            Stop();
            foreach (var clip in sequence) _pending.Enqueue(clip);
            Tick(_source.volume / .9f);
            return duration;
        }
        private void Stop()
        {
            _pending.Clear();
            if (_source != null) { _source.Stop(); _source.clip = null; }
        }
        public void Dispose() { _enabled = false; Stop(); if (_source != null) UnityEngine.Object.Destroy(_source); _clips.Clear(); }
    }
}
