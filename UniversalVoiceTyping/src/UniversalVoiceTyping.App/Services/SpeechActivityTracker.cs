using System;

namespace UniversalVoiceTyping.App.Services
{
    public readonly struct LiveMonitorDecision
    {
        public LiveMonitorDecision(bool shouldStopSilence, bool shouldFlushChunk)
        {
            ShouldStopSilence = shouldStopSilence;
            ShouldFlushChunk = shouldFlushChunk;
        }

        public bool ShouldStopSilence { get; }
        public bool ShouldFlushChunk { get; }
    }

    /// <summary>
    /// Tracks real speech vs background mic hum using an adaptive ambient noise floor
    /// and 2-frame speech hysteresis so room noise never blocks the 3-second auto-stop.
    /// </summary>
    public sealed class SpeechActivityTracker
    {
        public const float DefaultNoiseFloor = 0.035f;
        public const float MinThreshold = 0.055f;

        private readonly object _lock = new object();
        private float _noiseFloor = DefaultNoiseFloor;
        private int _consecutiveActiveFrames;
        private long _sessionStartTicks;
        private long _chunkStartTicks;
        private long _lastSpeechTicks;
        private bool _hasSpeechInChunk;
        private bool _hasSpeechInSession;

        public void Reset(long nowTicks, float initialNoiseFloor = DefaultNoiseFloor)
        {
            lock (_lock)
            {
                _noiseFloor = Clamp(initialNoiseFloor, 0.012f, 0.14f);
                _consecutiveActiveFrames = 0;
                _sessionStartTicks = nowTicks;
                _chunkStartTicks = nowTicks;
                _lastSpeechTicks = nowTicks;
                _hasSpeechInChunk = false;
                _hasSpeechInSession = false;
            }
        }

        public bool HasSpeechInSession
        {
            get
            {
                lock (_lock)
                {
                    return _hasSpeechInSession;
                }
            }
        }

        public float CurrentThreshold
        {
            get
            {
                lock (_lock)
                {
                    return ComputeThreshold(_noiseFloor);
                }
            }
        }

        public bool ProcessLevelSample(float scaledLevel, long nowTicks)
        {
            lock (_lock)
            {
                float threshold = ComputeThreshold(_noiseFloor);
                float strongPeakThreshold = Math.Max(0.14f, _noiseFloor * 3.0f);

                if (scaledLevel >= threshold)
                {
                    _consecutiveActiveFrames++;
                    bool isSpeech = _consecutiveActiveFrames >= 2 || scaledLevel >= strongPeakThreshold;
                    if (isSpeech)
                    {
                        _lastSpeechTicks = nowTicks;
                        _hasSpeechInChunk = true;
                        _hasSpeechInSession = true;
                        return true;
                    }

                    return false;
                }

                _consecutiveActiveFrames = 0;

                // Slowly adapt ambient noise floor when audio is clearly below speech threshold
                if (scaledLevel >= 0f && scaledLevel < threshold * 0.85f)
                {
                    float bounded = Math.Min(0.14f, scaledLevel);
                    _noiseFloor = Clamp((_noiseFloor * 0.90f) + (bounded * 0.10f), 0.012f, 0.14f);
                }

                return false;
            }
        }

        public LiveMonitorDecision EvaluateTick(
            long nowTicks,
            int silenceTimeoutSeconds,
            bool isChunkInFlight,
            double phrasePauseMs,
            double minChunkDurationForPauseFlushMs,
            double maxChunkDurationMs)
        {
            lock (_lock)
            {
                int timeoutSec = Math.Max(2, Math.Min(10, silenceTimeoutSeconds));
                double silenceStopMs = timeoutSec * 1000.0;

                double silenceMs = TimeSpan.FromTicks(Math.Max(0, nowTicks - _lastSpeechTicks)).TotalMilliseconds;
                double chunkAgeMs = TimeSpan.FromTicks(Math.Max(0, nowTicks - _chunkStartTicks)).TotalMilliseconds;
                double sessionAgeMs = TimeSpan.FromTicks(Math.Max(0, nowTicks - _sessionStartTicks)).TotalMilliseconds;

                // Auto-stop checks always take priority and never wait on background transcription
                bool reachedSilenceLimit = _hasSpeechInSession
                    ? silenceMs >= silenceStopMs
                    : sessionAgeMs >= silenceStopMs;

                if (reachedSilenceLimit)
                {
                    return new LiveMonitorDecision(shouldStopSilence: true, shouldFlushChunk: false);
                }

                if (!isChunkInFlight && _hasSpeechInChunk)
                {
                    bool pauseFlush = silenceMs >= phrasePauseMs && chunkAgeMs >= minChunkDurationForPauseFlushMs;
                    bool maxFlush = chunkAgeMs >= maxChunkDurationMs;
                    if (pauseFlush || maxFlush)
                    {
                        return new LiveMonitorDecision(shouldStopSilence: false, shouldFlushChunk: true);
                    }
                }

                return new LiveMonitorDecision(shouldStopSilence: false, shouldFlushChunk: false);
            }
        }

        public void MarkChunkDispatched(long nowTicks)
        {
            lock (_lock)
            {
                _hasSpeechInChunk = false;
                _chunkStartTicks = nowTicks;
            }
        }

        private static float ComputeThreshold(float noiseFloor)
        {
            return Math.Max(MinThreshold, noiseFloor * 1.9f);
        }

        private static float Clamp(float value, float min, float max)
        {
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }
    }
}
