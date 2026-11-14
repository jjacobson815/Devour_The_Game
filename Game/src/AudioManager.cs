using System;
using Godot;

namespace Accretion.Game;

/// <summary>
/// Zero-allocation procedural audio synthesizer driven by AudioStreamGenerator (44.1 kHz).
/// Synthesizes a 2-layer gravitational drone, pentatonic consumption chimes, skill transients,
/// mass-shed noise bursts, and a Shepard-riser ascension chord. Automatically muted in headless mode.
/// </summary>
public partial class AudioManager : Node
{
    private const float SampleRate = 44100f;
    private const float InvSampleRate = 1f / SampleRate;
    private const int MaxVoices = 12;

    private static readonly float[] PentatonicHz =
    {
        261.63f, 311.13f, 349.23f, 392.00f, 466.16f, 523.25f, 622.25f, 698.46f, 783.99f
    };

    private enum VoiceKind : byte { Sine = 0, Chirp = 1, Noise = 2, Shepard = 3 }

    private struct Voice
    {
        public bool Active;
        public VoiceKind Kind;
        public float Phase;
        public float Freq;
        public float TargetFreq;
        public float Amp;
        public float Elapsed;
        public float Duration;
    }

    private AudioStreamPlayer? _player;
    private AudioStreamGeneratorPlayback? _playback;
    private readonly Voice[] _voices = new Voice[MaxVoices];
    private int _nextVoice;
    private int _chimeStep;
    private double _chimeComboTimer;
    private uint _noiseState = 0x9E3779B9u;
    private bool _headless;

    private float _dronePhaseA;
    private float _dronePhaseB;
    private int _tierIndex = 1;
    private float _progress;
    private int _orbitCount;
    private bool _surgeActive;
    private bool _jetActive;
    private float _targetDroneAmp = 0.08f;
    private float _droneAmp = 0.08f;

    public override void _Ready()
    {
        _headless = DisplayServer.GetName().Equals("headless", StringComparison.OrdinalIgnoreCase)
            || OS.HasFeature("headless");
        if (_headless) return;

        var gen = new AudioStreamGenerator
        {
            MixRate = SampleRate,
            BufferLength = 0.05f,
        };
        _player = new AudioStreamPlayer
        {
            Name = "ProceduralSynthPlayer",
            Stream = gen,
            VolumeDb = -6f,
        };
        AddChild(_player);
        _player.Play();
        _playback = _player.GetStreamPlayback() as AudioStreamGeneratorPlayback;
    }

    public void SetSimState(int tierIndex, float progress, int orbitCount, bool surgeActive, bool jetActive, bool muted = false)
    {
        _tierIndex = tierIndex;
        _progress = progress;
        _orbitCount = orbitCount;
        _surgeActive = surgeActive;
        _jetActive = jetActive;
        _targetDroneAmp = muted ? 0f : (0.07f + MathF.Min(orbitCount, 12) * 0.004f + (jetActive ? 0.05f : 0f));
    }

    public void PlayConsume(float massHint)
    {
        if (_headless || _playback == null) return;
        int idx = _chimeStep % PentatonicHz.Length;
        _chimeStep = (_chimeStep + 1) % PentatonicHz.Length;
        _chimeComboTimer = 0.65;
        float baseHz = PentatonicHz[idx] * (massHint > 5f ? 0.5f : 1.0f);
        SpawnVoice(VoiceKind.Sine, baseHz, baseHz * 1.01f, 0.14f, 0.16f);
    }

    public void PlaySkill(int slot)
    {
        if (_headless || _playback == null) return;
        switch (slot)
        {
            case 0: // Phase-Shear Blink
                SpawnVoice(VoiceKind.Chirp, 620f, 180f, 0.22f, 0.18f);
                break;
            case 1: // Implosion Pulse
                SpawnVoice(VoiceKind.Chirp, 140f, 48f, 0.28f, 0.35f);
                SpawnVoice(VoiceKind.Sine, 220f, 110f, 0.14f, 0.25f);
                break;
            case 2: // Kinetic Rail Hurl
                SpawnVoice(VoiceKind.Noise, 800f, 200f, 0.22f, 0.14f);
                SpawnVoice(VoiceKind.Chirp, 440f, 130f, 0.20f, 0.16f);
                break;
            default: // Quasar Lance
                SpawnVoice(VoiceKind.Chirp, 280f, 760f, 0.22f, 0.45f);
                SpawnVoice(VoiceKind.Noise, 500f, 900f, 0.12f, 0.40f);
                break;
        }
    }

    public void PlayShedHit()
    {
        if (_headless || _playback == null) return;
        SpawnVoice(VoiceKind.Noise, 320f, 90f, 0.32f, 0.28f);
        SpawnVoice(VoiceKind.Chirp, 190f, 65f, 0.26f, 0.24f);
    }

    public void PlayAscension()
    {
        if (_headless || _playback == null) return;
        SpawnVoice(VoiceKind.Shepard, 110f, 440f, 0.22f, 1.1f);
        SpawnVoice(VoiceKind.Shepard, 165f, 660f, 0.18f, 1.1f);
        SpawnVoice(VoiceKind.Shepard, 220f, 880f, 0.14f, 1.1f);
    }

    private void SpawnVoice(VoiceKind kind, float freq, float targetFreq, float amp, float duration)
    {
        int slot = _nextVoice;
        _nextVoice = (_nextVoice + 1) % MaxVoices;
        _voices[slot] = new Voice
        {
            Active = true,
            Kind = kind,
            Phase = 0f,
            Freq = freq,
            TargetFreq = targetFreq,
            Amp = amp,
            Elapsed = 0f,
            Duration = duration,
        };
    }

    public override void _Process(double delta)
    {
        if (_headless || _playback == null) return;

        if (_chimeComboTimer > 0.0)
        {
            _chimeComboTimer -= delta;
            if (_chimeComboTimer <= 0.0) _chimeStep = 0;
        }

        int frames = _playback.GetFramesAvailable();
        if (frames <= 0) return;
        if (frames > 2048) frames = 2048;

        float baseDroneHz = 46f + (_tierIndex - 1) * 5.5f + _progress * 18f;
        float harmonicHz = baseDroneHz * (_surgeActive ? 1.5f : _jetActive ? 2.0f : 1.995f);

        for (int i = 0; i < frames; i++)
        {
            _droneAmp += (_targetDroneAmp - _droneAmp) * 0.002f;
            _dronePhaseA += baseDroneHz * InvSampleRate;
            if (_dronePhaseA >= 1f) _dronePhaseA -= 1f;
            _dronePhaseB += harmonicHz * InvSampleRate;
            if (_dronePhaseB >= 1f) _dronePhaseB -= 1f;

            float drone = (MathF.Sin(_dronePhaseA * MathF.Tau) * 0.65f
                + MathF.Sin(_dronePhaseB * MathF.Tau) * 0.35f) * _droneAmp;

            float voiceSum = 0f;
            for (int v = 0; v < MaxVoices; v++)
            {
                if (!_voices[v].Active) continue;
                ref var vc = ref _voices[v];
                vc.Elapsed += InvSampleRate;
                if (vc.Elapsed >= vc.Duration)
                {
                    vc.Active = false;
                    continue;
                }
                float t = vc.Elapsed / vc.Duration;
                float env = vc.Kind == VoiceKind.Shepard
                    ? MathF.Sin(t * MathF.PI)
                    : (1f - t) * (1f - t);

                float f = vc.Freq + (vc.TargetFreq - vc.Freq) * t;
                vc.Phase += f * InvSampleRate;
                if (vc.Phase >= 1f) vc.Phase -= 1f;

                float sample;
                if (vc.Kind == VoiceKind.Noise)
                {
                    _noiseState ^= _noiseState << 13;
                    _noiseState ^= _noiseState >> 17;
                    _noiseState ^= _noiseState << 5;
                    sample = ((_noiseState & 0xFFFF) * (1f / 32768f) - 1f) * 0.55f
                        + MathF.Sin(vc.Phase * MathF.Tau) * 0.45f;
                }
                else
                {
                    sample = MathF.Sin(vc.Phase * MathF.Tau);
                }

                voiceSum += sample * env * vc.Amp;
            }

            float mixed = MathF.Tanh(drone + voiceSum);
            _playback.PushFrame(new Vector2(mixed, mixed));
        }
    }
}
