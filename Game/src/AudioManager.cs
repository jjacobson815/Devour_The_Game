using System;
using Godot;

namespace Accretion.Game;

/// <summary>
/// Voice allocation priority for <see cref="AudioManager"/>.
/// Higher-priority cues (warnings, skills, bosses, endings) are never cut off by lower-priority chatter.
/// </summary>
public enum AudioPriority : byte
{
    Low = 0,
    Normal = 1,
    High = 2,
    Critical = 3,
}

/// <summary>
/// Gameplay warning cues synthesized by <see cref="AudioManager"/>.
/// </summary>
public enum WarningKind : byte
{
    LowMass = 0,
    Destabilized = 1,
    Paralyzed = 2,
    BossThreat = 3,
}

/// <summary>
/// Zero-allocation procedural audio synthesizer driven by AudioStreamGenerator (44.1 kHz).
/// Synthesizes a 2-layer gravitational drone plus priority-managed procedural cues for all combat,
/// pickup/progression, warning, menu/UI, and ending events. Zero audio asset files; automatically
/// muted in headless mode.
/// </summary>
public partial class AudioManager : Node
{
    private const float SampleRate = 44100f;
    private const float InvSampleRate = 1f / SampleRate;
    private const int MaxVoices = 20;

    private static readonly float[] PentatonicHz =
    {
        261.63f, 311.13f, 349.23f, 392.00f, 466.16f, 523.25f, 622.25f, 698.46f, 783.99f
    };

    private enum VoiceKind : byte
    {
        Sine = 0,
        Chirp = 1,
        Noise = 2,
        Shepard = 3,
        Triangle = 4,
        Bell = 5,
    }

    private struct Voice
    {
        public bool Active;
        public VoiceKind Kind;
        public AudioPriority Priority;
        public float Phase;
        public float OvertonePhase;
        public float Freq;
        public float TargetFreq;
        public float Amp;
        public float Delay;
        public float Elapsed;
        public float Duration;
    }

    private AudioStreamPlayer? _player;
    private AudioStreamGeneratorPlayback? _playback;
    private readonly Voice[] _voices = new Voice[MaxVoices];
    private int _chimeStep;
    private double _chimeComboTimer;
    private double _consumeCooldown;
    private double _ballisticCooldown;
    private double _deflectCooldown;
    private double _critCooldown;
    private double _armorCooldown;
    private double _tetherCooldown;
    private double _hoverCooldown;
    private double _volumePreviewCooldown;
    private double _warningCooldown;
    private uint _noiseState = 0x9E3779B9u;
    private bool _headless;

    private float _masterVolume = 1.0f;
    private bool _muted;

    private float _dronePhaseA;
    private float _dronePhaseB;
    private int _tierIndex = 1;
    private float _progress;
    private int _orbitCount;
    private bool _surgeActive;
    private bool _jetActive;
    private float _targetDroneAmp = 0.08f;
    private float _droneAmp = 0.08f;

    /// <summary>Linear master volume in [0, 1].</summary>
    public float MasterVolume => _masterVolume;

    /// <summary>True when master audio is muted.</summary>
    public bool IsMuted => _muted;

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
        ApplyMasterBusGain();
    }

    /// <summary>Sets linear master volume in [0, 1], through Godot's Master bus.</summary>
    public void SetMasterVolume(float linear)
    {
        _masterVolume = Mathf.Clamp(linear, 0f, 1f);
        if (_muted && _masterVolume > 0.01f)
            _muted = false;
        ApplyMasterBusGain();
    }

    /// <summary>Mutes or unmutes master audio without losing the stored volume level.</summary>
    public void SetMuted(bool muted)
    {
        _muted = muted;
        ApplyMasterBusGain();
    }

    /// <summary>Toggles master mute state.</summary>
    public void ToggleMute() => SetMuted(!_muted);

    private void ApplyMasterBusGain()
    {
        if (_headless) return;
        if (AudioServer.GetBusCount() <= 0) return;
        AudioServer.SetBusMute(0, _muted || _masterVolume <= 0.001f);
        float db = _masterVolume <= 0.001f ? -80f : Mathf.LinearToDb(_masterVolume);
        AudioServer.SetBusVolumeDb(0, db);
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

    // -------------------------------------------------------------------------
    // Combat & Core Physics Cues
    // -------------------------------------------------------------------------

    public void PlayConsume(float massHint)
    {
        if (_headless || _playback == null || _consumeCooldown > 0.0) return;
        _consumeCooldown = 0.035;
        int idx = _chimeStep % PentatonicHz.Length;
        _chimeStep = (_chimeStep + 1) % PentatonicHz.Length;
        _chimeComboTimer = 0.65;
        float baseHz = PentatonicHz[idx] * (massHint > 5f ? 0.5f : 1.0f);
        SpawnVoice(VoiceKind.Sine, baseHz, baseHz * 1.01f, 0.13f, 0.15f, AudioPriority.Low);
    }

    public void PlaySkill(int slot)
    {
        if (_headless || _playback == null) return;
        switch (slot)
        {
            case 0: // Phase-Shear Blink
                SpawnVoice(VoiceKind.Chirp, 620f, 180f, 0.22f, 0.18f, AudioPriority.High);
                break;
            case 1: // Implosion Pulse
                SpawnVoice(VoiceKind.Chirp, 140f, 48f, 0.28f, 0.35f, AudioPriority.High);
                SpawnVoice(VoiceKind.Sine, 220f, 110f, 0.14f, 0.25f, AudioPriority.Normal);
                break;
            case 2: // Kinetic Rail Hurl
                SpawnVoice(VoiceKind.Noise, 800f, 200f, 0.22f, 0.14f, AudioPriority.High);
                SpawnVoice(VoiceKind.Chirp, 440f, 130f, 0.20f, 0.16f, AudioPriority.High);
                break;
            default: // Quasar Lance
                SpawnVoice(VoiceKind.Chirp, 280f, 760f, 0.22f, 0.45f, AudioPriority.High);
                SpawnVoice(VoiceKind.Noise, 500f, 900f, 0.12f, 0.40f, AudioPriority.Normal);
                break;
        }
    }

    public void PlayShedHit()
    {
        if (_headless || _playback == null) return;
        SpawnVoice(VoiceKind.Noise, 320f, 90f, 0.32f, 0.28f, AudioPriority.High);
        SpawnVoice(VoiceKind.Chirp, 190f, 65f, 0.26f, 0.24f, AudioPriority.High);
    }

    public void PlayArmorStrip()
    {
        if (_headless || _playback == null || _armorCooldown > 0.0) return;
        _armorCooldown = 0.06;
        SpawnVoice(VoiceKind.Bell, 720f, 420f, 0.20f, 0.16f, AudioPriority.High);
        SpawnVoice(VoiceKind.Noise, 1200f, 480f, 0.14f, 0.10f, AudioPriority.Normal);
    }

    public void PlayBallisticHit()
    {
        if (_headless || _playback == null || _ballisticCooldown > 0.0) return;
        _ballisticCooldown = 0.07;
        SpawnVoice(VoiceKind.Chirp, 185f, 58f, 0.24f, 0.14f, AudioPriority.Normal);
        SpawnVoice(VoiceKind.Noise, 520f, 160f, 0.12f, 0.08f, AudioPriority.Low);
    }

    public void PlayWallShatter()
    {
        if (_headless || _playback == null) return;
        SpawnVoice(VoiceKind.Noise, 950f, 220f, 0.26f, 0.26f, AudioPriority.High);
        SpawnVoice(VoiceKind.Bell, 880f, 340f, 0.20f, 0.28f, AudioPriority.High);
        SpawnVoice(VoiceKind.Chirp, 160f, 52f, 0.22f, 0.22f, AudioPriority.Normal);
    }

    public void PlayTidalShearCrit()
    {
        if (_headless || _playback == null || _critCooldown > 0.0) return;
        _critCooldown = 0.15;
        SpawnVoice(VoiceKind.Bell, 660f, 990f, 0.22f, 0.22f, AudioPriority.High);
        SpawnVoice(VoiceKind.Chirp, 330f, 880f, 0.16f, 0.16f, AudioPriority.Normal);
    }

    public void PlayLensingDeflect()
    {
        if (_headless || _playback == null || _deflectCooldown > 0.0) return;
        _deflectCooldown = 0.12;
        SpawnVoice(VoiceKind.Triangle, 460f, 920f, 0.16f, 0.14f, AudioPriority.Normal);
    }

    public void PlayTetherBreak()
    {
        if (_headless || _playback == null || _tetherCooldown > 0.0) return;
        _tetherCooldown = 0.05;
        SpawnVoice(VoiceKind.Chirp, 520f, 210f, 0.12f, 0.09f, AudioPriority.Low);
    }

    public void PlayGravityShift()
    {
        if (_headless || _playback == null) return;
        SpawnVoice(VoiceKind.Triangle, 92f, 148f, 0.18f, 0.28f, AudioPriority.Normal);
    }

    public void PlayBossPulse()
    {
        if (_headless || _playback == null) return;
        SpawnVoice(VoiceKind.Chirp, 108f, 38f, 0.30f, 0.42f, AudioPriority.High);
        SpawnVoice(VoiceKind.Noise, 240f, 80f, 0.16f, 0.30f, AudioPriority.Normal);
    }

    public void PlayBossShellBreak()
    {
        if (_headless || _playback == null) return;
        SpawnVoice(VoiceKind.Noise, 760f, 120f, 0.30f, 0.40f, AudioPriority.Critical);
        SpawnVoice(VoiceKind.Bell, 523.25f, 261.63f, 0.24f, 0.55f, AudioPriority.Critical);
        SpawnVoice(VoiceKind.Chirp, 140f, 42f, 0.28f, 0.48f, AudioPriority.High, delay: 0.05f);
    }

    public void PlayKillConfirm()
    {
        if (_headless || _playback == null) return;
        SpawnVoice(VoiceKind.Bell, 523.25f, 523.25f, 0.20f, 0.18f, AudioPriority.High);
        SpawnVoice(VoiceKind.Bell, 783.99f, 783.99f, 0.22f, 0.28f, AudioPriority.High, delay: 0.08f);
    }

    // -------------------------------------------------------------------------
    // Pickups, Progression & Upgrades
    // -------------------------------------------------------------------------

    public void PlayPickupBuff()
    {
        if (_headless || _playback == null) return;
        SpawnVoice(VoiceKind.Triangle, 440f, 659.25f, 0.16f, 0.16f, AudioPriority.Normal);
        SpawnVoice(VoiceKind.Sine, 659.25f, 880f, 0.12f, 0.18f, AudioPriority.Normal, delay: 0.06f);
    }

    public void PlayCoreSocketed()
    {
        if (_headless || _playback == null) return;
        SpawnVoice(VoiceKind.Bell, 392.00f, 392.00f, 0.20f, 0.36f, AudioPriority.High);
        SpawnVoice(VoiceKind.Bell, 587.33f, 587.33f, 0.20f, 0.40f, AudioPriority.High, delay: 0.08f);
        SpawnVoice(VoiceKind.Bell, 783.99f, 783.99f, 0.22f, 0.50f, AudioPriority.High, delay: 0.16f);
    }

    public void PlayLevelUp()
    {
        if (_headless || _playback == null) return;
        SpawnVoice(VoiceKind.Triangle, 349.23f, 349.23f, 0.18f, 0.18f, AudioPriority.High);
        SpawnVoice(VoiceKind.Bell, 523.25f, 523.25f, 0.20f, 0.30f, AudioPriority.High, delay: 0.09f);
    }

    public void PlayDraftOpen()
    {
        if (_headless || _playback == null) return;
        SpawnVoice(VoiceKind.Bell, 466.16f, 523.25f, 0.18f, 0.22f, AudioPriority.High);
        SpawnVoice(VoiceKind.Sine, 698.46f, 783.99f, 0.14f, 0.28f, AudioPriority.High, delay: 0.07f);
    }

    public void PlayDraftPick()
    {
        if (_headless || _playback == null) return;
        SpawnVoice(VoiceKind.Triangle, 523.25f, 659.25f, 0.18f, 0.18f, AudioPriority.High);
        SpawnVoice(VoiceKind.Bell, 783.99f, 783.99f, 0.18f, 0.26f, AudioPriority.High, delay: 0.06f);
    }

    public void PlaySynergyUnlock()
    {
        if (_headless || _playback == null) return;
        SpawnVoice(VoiceKind.Bell, 392.00f, 392.00f, 0.20f, 0.45f, AudioPriority.Critical);
        SpawnVoice(VoiceKind.Bell, 493.88f, 493.88f, 0.20f, 0.48f, AudioPriority.Critical, delay: 0.08f);
        SpawnVoice(VoiceKind.Bell, 587.33f, 783.99f, 0.22f, 0.55f, AudioPriority.Critical, delay: 0.16f);
    }

    // -------------------------------------------------------------------------
    // Warnings & Objective Milestones
    // -------------------------------------------------------------------------

    public void PlayWarning(WarningKind kind)
    {
        if (_headless || _playback == null) return;
        if (kind == WarningKind.LowMass && _warningCooldown > 0.0) return;

        switch (kind)
        {
            case WarningKind.LowMass:
                _warningCooldown = 1.9;
                SpawnVoice(VoiceKind.Triangle, 520f, 440f, 0.18f, 0.14f, AudioPriority.High);
                SpawnVoice(VoiceKind.Triangle, 520f, 440f, 0.18f, 0.14f, AudioPriority.High, delay: 0.18f);
                break;
            case WarningKind.Destabilized:
                SpawnVoice(VoiceKind.Chirp, 340f, 150f, 0.22f, 0.24f, AudioPriority.High);
                break;
            case WarningKind.Paralyzed:
                SpawnVoice(VoiceKind.Noise, 640f, 260f, 0.20f, 0.16f, AudioPriority.High);
                SpawnVoice(VoiceKind.Chirp, 260f, 180f, 0.18f, 0.14f, AudioPriority.High, delay: 0.12f);
                break;
            default: // BossThreat
                PlayBossWarning();
                break;
        }
    }

    public void PlayAnchorBroken()
    {
        if (_headless || _playback == null) return;
        SpawnVoice(VoiceKind.Noise, 620f, 140f, 0.24f, 0.26f, AudioPriority.High);
        SpawnVoice(VoiceKind.Bell, 329.63f, 659.25f, 0.22f, 0.42f, AudioPriority.High, delay: 0.06f);
    }

    public void PlayObjectiveUnlock()
    {
        if (_headless || _playback == null) return;
        SpawnVoice(VoiceKind.Triangle, 293.66f, 293.66f, 0.20f, 0.35f, AudioPriority.Critical);
        SpawnVoice(VoiceKind.Bell, 440.00f, 440.00f, 0.22f, 0.42f, AudioPriority.Critical, delay: 0.10f);
        SpawnVoice(VoiceKind.Bell, 587.33f, 587.33f, 0.24f, 0.55f, AudioPriority.Critical, delay: 0.20f);
    }

    public void PlayBossWarning()
    {
        if (_headless || _playback == null) return;
        SpawnVoice(VoiceKind.Triangle, 82.41f, 65.41f, 0.28f, 0.70f, AudioPriority.Critical);
        SpawnVoice(VoiceKind.Chirp, 164.81f, 130.81f, 0.20f, 0.65f, AudioPriority.Critical, delay: 0.08f);
        SpawnVoice(VoiceKind.Bell, 246.94f, 233.08f, 0.16f, 0.55f, AudioPriority.High, delay: 0.18f);
    }

    public void PlayGuideStepComplete()
    {
        if (_headless || _playback == null) return;
        SpawnVoice(VoiceKind.Sine, 523.25f, 659.25f, 0.14f, 0.16f, AudioPriority.Normal);
    }

    // -------------------------------------------------------------------------
    // Endings & Ascension
    // -------------------------------------------------------------------------

    public void PlayAscension()
    {
        if (_headless || _playback == null) return;
        SpawnVoice(VoiceKind.Shepard, 110f, 440f, 0.22f, 1.1f, AudioPriority.Critical);
        SpawnVoice(VoiceKind.Shepard, 165f, 660f, 0.18f, 1.1f, AudioPriority.Critical);
        SpawnVoice(VoiceKind.Shepard, 220f, 880f, 0.14f, 1.1f, AudioPriority.Critical);
    }

    public void PlayVictoryFanfare()
    {
        if (_headless || _playback == null) return;
        SpawnVoice(VoiceKind.Bell, 261.63f, 261.63f, 0.22f, 0.90f, AudioPriority.Critical);
        SpawnVoice(VoiceKind.Bell, 329.63f, 329.63f, 0.20f, 0.90f, AudioPriority.Critical, delay: 0.12f);
        SpawnVoice(VoiceKind.Bell, 392.00f, 392.00f, 0.22f, 1.00f, AudioPriority.Critical, delay: 0.24f);
        SpawnVoice(VoiceKind.Shepard, 523.25f, 587.33f, 0.20f, 1.15f, AudioPriority.Critical, delay: 0.36f);
    }

    public void PlayDefeatStinger()
    {
        if (_headless || _playback == null) return;
        SpawnVoice(VoiceKind.Triangle, 220.00f, 196.00f, 0.22f, 0.50f, AudioPriority.Critical);
        SpawnVoice(VoiceKind.Triangle, 174.61f, 146.83f, 0.24f, 0.65f, AudioPriority.Critical, delay: 0.22f);
        SpawnVoice(VoiceKind.Chirp, 110.00f, 44.00f, 0.26f, 0.90f, AudioPriority.Critical, delay: 0.42f);
    }

    // -------------------------------------------------------------------------
    // Menu & UI Cues
    // -------------------------------------------------------------------------

    public void PlayUiHover()
    {
        if (_headless || _playback == null || _hoverCooldown > 0.0) return;
        _hoverCooldown = 0.045;
        SpawnVoice(VoiceKind.Sine, 620f, 680f, 0.07f, 0.05f, AudioPriority.Low);
    }

    public void PlayUiClick()
    {
        if (_headless || _playback == null) return;
        SpawnVoice(VoiceKind.Triangle, 540f, 720f, 0.13f, 0.08f, AudioPriority.Normal);
    }

    public void PlayUiConfirm()
    {
        if (_headless || _playback == null) return;
        SpawnVoice(VoiceKind.Triangle, 440f, 554.37f, 0.16f, 0.14f, AudioPriority.High);
        SpawnVoice(VoiceKind.Bell, 659.25f, 659.25f, 0.16f, 0.20f, AudioPriority.High, delay: 0.06f);
    }

    public void PlayUiCancel()
    {
        if (_headless || _playback == null) return;
        SpawnVoice(VoiceKind.Triangle, 420f, 280f, 0.13f, 0.11f, AudioPriority.Normal);
    }

    public void PlayPauseToggle(bool paused)
    {
        if (_headless || _playback == null) return;
        if (paused)
            SpawnVoice(VoiceKind.Triangle, 480f, 260f, 0.16f, 0.14f, AudioPriority.High);
        else
            SpawnVoice(VoiceKind.Triangle, 280f, 520f, 0.16f, 0.14f, AudioPriority.High);
    }

    public void PlayVolumePreview()
    {
        if (_headless || _playback == null || _volumePreviewCooldown > 0.0) return;
        _volumePreviewCooldown = 0.09;
        SpawnVoice(VoiceKind.Sine, 523.25f, 523.25f, 0.14f, 0.09f, AudioPriority.Normal);
    }

    // -------------------------------------------------------------------------
    // Priority-Aware Zero-Allocation Voice Allocator
    // -------------------------------------------------------------------------

    private void SpawnVoice(
        VoiceKind kind,
        float freq,
        float targetFreq,
        float amp,
        float duration,
        AudioPriority priority = AudioPriority.Normal,
        float delay = 0f)
    {
        int slot = FindVoiceSlot(priority);
        if (slot < 0) return; // All slots hold strictly higher-priority voices; never cut them off.

        _voices[slot] = new Voice
        {
            Active = true,
            Kind = kind,
            Priority = priority,
            Phase = 0f,
            OvertonePhase = 0f,
            Freq = freq,
            TargetFreq = targetFreq,
            Amp = amp,
            Delay = delay,
            Elapsed = 0f,
            Duration = duration,
        };
    }

    private int FindVoiceSlot(AudioPriority incomingPriority)
    {
        // 1. Prefer any free slot.
        for (int i = 0; i < MaxVoices; i++)
        {
            if (!_voices[i].Active) return i;
        }

        // 2. Otherwise steal the most-finished voice with the lowest priority <= incomingPriority.
        int victim = -1;
        AudioPriority lowestPriority = incomingPriority;
        float highestProgress = -1f;

        for (int i = 0; i < MaxVoices; i++)
        {
            ref readonly var v = ref _voices[i];
            if (v.Priority > incomingPriority) continue;

            float progress = v.Duration > 0f ? v.Elapsed / v.Duration : 1f;
            if (victim < 0 || v.Priority < lowestPriority || (v.Priority == lowestPriority && progress > highestProgress))
            {
                victim = i;
                lowestPriority = v.Priority;
                highestProgress = progress;
            }
        }

        return victim;
    }

    // -------------------------------------------------------------------------
    // Zero-Allocation 44.1 kHz Mixing Loop
    // -------------------------------------------------------------------------

    public override void _Process(double delta)
    {
        if (_headless || _playback == null) return;

        if (_chimeComboTimer > 0.0)
        {
            _chimeComboTimer -= delta;
            if (_chimeComboTimer <= 0.0) _chimeStep = 0;
        }
        if (_consumeCooldown > 0.0) _consumeCooldown -= delta;
        if (_ballisticCooldown > 0.0) _ballisticCooldown -= delta;
        if (_deflectCooldown > 0.0) _deflectCooldown -= delta;
        if (_critCooldown > 0.0) _critCooldown -= delta;
        if (_armorCooldown > 0.0) _armorCooldown -= delta;
        if (_tetherCooldown > 0.0) _tetherCooldown -= delta;
        if (_hoverCooldown > 0.0) _hoverCooldown -= delta;
        if (_volumePreviewCooldown > 0.0) _volumePreviewCooldown -= delta;
        if (_warningCooldown > 0.0) _warningCooldown -= delta;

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
                if (vc.Delay > 0f)
                {
                    vc.Delay -= InvSampleRate;
                    continue;
                }

                vc.Elapsed += InvSampleRate;
                if (vc.Elapsed >= vc.Duration)
                {
                    vc.Active = false;
                    continue;
                }

                float t = vc.Elapsed / vc.Duration;
                // A few milliseconds of fade-in: starting at full strength would click.
                float env = vc.Kind == VoiceKind.Shepard
                    ? MathF.Sin(t * MathF.PI)
                    : (1f - t) * (1f - t) * MathF.Min(1f, vc.Elapsed * (1f / 0.003f));

                float f = vc.Freq + (vc.TargetFreq - vc.Freq) * t;
                vc.Phase += f * InvSampleRate;
                if (vc.Phase >= 1f) vc.Phase -= 1f;
                // The bell's overtone is no whole multiple, so it needs its own phase or it jumps at every wrap.
                vc.OvertonePhase += f * 2.756f * InvSampleRate;
                if (vc.OvertonePhase >= 1f) vc.OvertonePhase -= 1f;

                float sample;
                switch (vc.Kind)
                {
                    case VoiceKind.Noise:
                        _noiseState ^= _noiseState << 13;
                        _noiseState ^= _noiseState >> 17;
                        _noiseState ^= _noiseState << 5;
                        sample = ((_noiseState & 0xFFFF) * (1f / 32768f) - 1f) * 0.55f
                            + MathF.Sin(vc.Phase * MathF.Tau) * 0.45f;
                        break;
                    case VoiceKind.Triangle:
                        sample = 1f - 4f * MathF.Abs(vc.Phase - 0.5f);
                        break;
                    case VoiceKind.Bell:
                        sample = MathF.Sin(vc.Phase * MathF.Tau) * 0.70f
                            + MathF.Sin(vc.OvertonePhase * MathF.Tau) * 0.30f * (1f - t);
                        break;
                    default:
                        sample = MathF.Sin(vc.Phase * MathF.Tau);
                        break;
                }

                voiceSum += sample * env * vc.Amp;
            }

            float mixed = MathF.Tanh(drone + voiceSum);
            _playback.PushFrame(new Vector2(mixed, mixed));
        }
    }
}
