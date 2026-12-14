using System;
using System.Threading;
using NAudio.Wave;
using DesktopFX.Engine;

namespace DesktopFX.Services;

public enum AmbientScene
{
    None = 0,
    Rain = 1,
    Thunder = 2,
    Wind = 3,
    Breeze = 4,
    Water = 5,
    Forest = 6,
    Fire = 7,
}

/// <summary>
/// 主题环境音:用程序实时合成雨声、雷声、风声、水声、林间与篝火声,不依赖外部音频文件。
/// 切换主题时旧声音淡出、新声音淡入。
/// </summary>
public sealed class AmbientSoundService : IDisposable
{
    private readonly object _sync = new();
    private WaveOutEvent? _output;
    private AmbientSampleProvider? _provider;
    private bool _disposed;
    private bool _failing;
    private DateTime _disabledSince;

    public bool IsAvailable => _output != null && _provider != null;

    public string Status { get; private set; } = "未启用";

    public static AmbientScene ForTheme(ThemeKind kind) => kind switch
    {
        ThemeKind.Rain or ThemeKind.NeonRain => AmbientScene.Rain,
        ThemeKind.Thunderstorm => AmbientScene.Thunder,
        ThemeKind.Ripples or ThemeKind.Bubble => AmbientScene.Water,
        ThemeKind.Ember => AmbientScene.Fire,
        ThemeKind.Leaf or ThemeKind.Ginkgo or ThemeKind.Sakura or ThemeKind.Dandelion
            or ThemeKind.FireflyGrove or ThemeKind.PetalTornado or ThemeKind.Butterfly => AmbientScene.Forest,
        ThemeKind.CloudSea or ThemeKind.Ink => AmbientScene.Breeze,
        _ => AmbientScene.Wind,
    };

    public void Update(AmbientScene scene, bool enabled, float volume)
    {
        if (_disposed || _failing) return;

        lock (_sync)
        {
            float target = Math.Clamp(volume, 0f, 1f) * 0.7f;

            if (enabled)
            {
                _disabledSince = default;
                if (_output == null) StartLocked();
                if (_provider != null)
                {
                    _provider.RequestScene(scene);
                    _provider.TargetVolume = target;
                }
            }
            else if (_output != null)
            {
                if (_provider != null)
                {
                    _provider.TargetVolume = 0f;
                    if (scene != AmbientScene.None) _provider.RequestScene(AmbientScene.None);
                }

                if (_disabledSince == default)
                {
                    _disabledSince = DateTime.UtcNow;
                }
                else if ((DateTime.UtcNow - _disabledSince).TotalMilliseconds > 1300)
                {
                    StopLocked();
                }
            }
        }
    }

    private void StartLocked()
    {
        try
        {
            _provider = new AmbientSampleProvider();
            var output = new WaveOutEvent { DesiredLatency = 220, NumberOfBuffers = 3 };
            output.Init(_provider);
            output.Play();
            _output = output;
            Status = "播放中";
        }
        catch (Exception ex)
        {
            Status = "不可用:" + ex.Message;
            _failing = true;
            try { _output?.Dispose(); } catch { }
            _output = null;
            _provider = null;
        }
    }

    private void StopLocked()
    {
        WaveOutEvent? output = _output;
        _output = null;
        _provider = null;
        try
        {
            output?.Stop();
            output?.Dispose();
        }
        catch
        {
            // 忽略
        }

        Status = "未启用";
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        lock (_sync)
        {
            StopLocked();
        }
    }
}

internal sealed class AmbientSampleProvider : ISampleProvider
{
    private const int SampleRate = 44100;
    private const float Dt = 1f / SampleRate;
    private const float TwoPi = (float)(Math.PI * 2.0);

    private readonly WaveFormat _format;

    private volatile int _requestedScene;
    private volatile float _targetVolume;

    private int _scene;
    private float _fade;
    private float _volume;

    private uint _rngL = 0x1234567u;
    private uint _rngR = 0x89ABCDEu;
    private uint _rngE = 0x51F15EEDu;

    private float _lpL1, _lpL2, _lpR1, _lpR2;
    private float _lpHL1, _lpHL2, _lpHR1, _lpHR2;
    private float _phL, _phR, _phX;

    private float _eventL, _eventR;

    private float _dropEnvL, _dropEnvR, _dropPhaseL, _dropPhaseR, _dropFreqL, _dropFreqR;

    private float _thunderTimer, _thunderPhase, _thunderDur, _thunderRollPhase;

    private float _birdTimer, _birdElapsed, _birdNoteDur, _birdFreq, _birdPhase, _birdGap;
    private int _birdNotesLeft;

    private float _crackleEnvL, _crackleEnvR, _crackleDecayL, _crackleDecayR;

    public AmbientSampleProvider()
    {
        _format = WaveFormat.CreateIeeeFloatWaveFormat(SampleRate, 2);
    }

    public WaveFormat WaveFormat => _format;

    public float TargetVolume
    {
        get => _targetVolume;
        set => _targetVolume = Math.Clamp(value, 0f, 1f);
    }

    public void RequestScene(AmbientScene scene) => _requestedScene = (int)scene;

    public int Read(float[] buffer, int offset, int count)
    {
        int frames = count / 2;
        for (int f = 0; f < frames; f++)
        {
            int req = _requestedScene;
            if (_scene != req && _fade <= 0.0005f)
            {
                _scene = req;
                ResetScene();
            }

            float fadeTarget = _scene == req && req != 0 ? 1f : 0f;
            _fade = MoveTowards(_fade, fadeTarget, Dt / 0.9f);
            _volume += (_targetVolume - _volume) * 0.00035f;

            float l = 0f, r = 0f;
            switch ((AmbientScene)_scene)
            {
                case AmbientScene.Rain:
                    GenerateRain(out l, out r);
                    break;
                case AmbientScene.Thunder:
                    GenerateRain(out l, out r);
                    GenerateThunder(out l, out r);
                    break;
                case AmbientScene.Wind:
                    GenerateWind(1.0f, 0.11f, out l, out r);
                    break;
                case AmbientScene.Breeze:
                    GenerateWind(0.72f, 0.08f, out l, out r);
                    break;
                case AmbientScene.Water:
                    GenerateWater(out l, out r);
                    break;
                case AmbientScene.Forest:
                    GenerateWind(0.8f, 0.10f, out l, out r);
                    GenerateForestExtra(ref l, ref r);
                    break;
                case AmbientScene.Fire:
                    GenerateFire(out l, out r);
                    break;
            }

            float gain = _fade * _volume;
            int o = offset + f * 2;
            buffer[o] = Math.Clamp(l * gain, -1f, 1f);
            buffer[o + 1] = Math.Clamp(r * gain, -1f, 1f);
        }

        if ((count & 1) != 0)
        {
            buffer[offset + count - 1] = 0f;
        }

        return count;
    }

    private void ResetScene()
    {
        _lpL1 = _lpL2 = _lpR1 = _lpR2 = 0f;
        _lpHL1 = _lpHL2 = _lpHR1 = _lpHR2 = 0f;
        _phL = 0.3f;
        _phR = 1.7f;
        _phX = 0.5f;

        _eventL = 0.35f;
        _eventR = 0.95f;
        _dropEnvL = _dropEnvR = 0f;
        _dropPhaseL = _dropPhaseR = 0f;

        _thunderTimer = 5f;
        _thunderPhase = 0f;
        _thunderDur = 0f;
        _thunderRollPhase = 0f;

        _birdTimer = 3.5f;
        _birdNotesLeft = 0;
        _birdElapsed = 0f;
        _birdGap = 0f;
        _birdPhase = 0f;

        _crackleEnvL = _crackleEnvR = 0f;
        _fade = 0f;
    }

    private static float MoveTowards(float current, float target, float maxDelta)
    {
        if (MathF.Abs(target - current) <= maxDelta) return target;
        return current + MathF.Sign(target - current) * maxDelta;
    }

    private static float NextNoise(ref uint state)
    {
        state ^= state << 13;
        state ^= state >> 17;
        state ^= state << 5;
        return (state & 0xFFFFFF) / 8388607.5f - 1f;
    }

    private void GenerateRain(out float l, out float r)
    {
        float nl = NextNoise(ref _rngL);
        float nr = NextNoise(ref _rngR);

        _lpL1 += 0.025f * (nl - _lpL1);
        float hl = nl - _lpL1;
        _lpL2 += 0.5f * (hl - _lpL2);

        _lpR1 += 0.025f * (nr - _lpR1);
        float hr = nr - _lpR1;
        _lpR2 += 0.5f * (hr - _lpR2);

        _phL += Dt * TwoPi * 0.07f;
        _phR += Dt * TwoPi * 0.09f;
        float ampL = 0.72f + 0.20f * MathF.Sin(_phL) + 0.08f * MathF.Sin(_phL * 2.3f + 1.1f);
        float ampR = 0.72f + 0.20f * MathF.Sin(_phR + 0.6f) + 0.08f * MathF.Sin(_phR * 2.1f + 0.3f);

        l = _lpL2 * ampL;
        r = _lpR2 * ampR;
    }

    private void GenerateThunder(out float l, out float r)
    {
        l = 0f;
        r = 0f;

        _thunderTimer -= Dt;
        if (_thunderTimer <= 0f)
        {
            _thunderTimer = 8f + (NextNoise(ref _rngE) + 1f) * 7f;
            _thunderPhase = 0f;
            _thunderDur = 3.2f + (NextNoise(ref _rngE) + 1f) * 2.4f;
            _thunderRollPhase = 0f;
        }

        if (_thunderDur <= 0f) return;

        _thunderPhase += Dt;
        if (_thunderPhase >= _thunderDur)
        {
            _thunderDur = 0f;
            return;
        }

        float p = _thunderPhase;
        float env = (1f - MathF.Exp(-p * 5.5f)) * MathF.Exp(-p * 0.9f);
        _thunderRollPhase += Dt * TwoPi * 0.33f;
        float roll = 0.72f + 0.28f * MathF.Sin(_thunderRollPhase) + 0.12f * NextNoise(ref _rngE);
        if (roll < 0.2f) roll = 0.2f;

        float nl = NextNoise(ref _rngR);
        float nr = NextNoise(ref _rngL);
        _lpHL1 += 0.012f * (nl - _lpHL1);
        _lpHL2 += 0.035f * (_lpHL1 - _lpHL2);
        _lpHR1 += 0.012f * (nr - _lpHR1);
        _lpHR2 += 0.035f * (_lpHR1 - _lpHR2);

        float g = env * roll * 5.5f;
        l = _lpHL2 * g;
        r = _lpHR2 * g;
    }

    private void GenerateWind(float gain, float lfoHz, out float l, out float r)
    {
        float nl = NextNoise(ref _rngL);
        float nr = NextNoise(ref _rngR);

        _phL += Dt * TwoPi * lfoHz;
        _phR += Dt * TwoPi * lfoHz * 1.13f;

        float modL = 0.55f + 0.30f * MathF.Sin(_phL) + 0.15f * MathF.Sin(_phL * 2.37f + 0.8f);
        float modR = 0.55f + 0.30f * MathF.Sin(_phR + 0.5f) + 0.15f * MathF.Sin(_phR * 2.11f + 1.7f);
        if (modL < 0f) modL = 0f;
        if (modR < 0f) modR = 0f;

        float cutL = 0.0025f + 0.012f * modL * modL;
        float cutR = 0.0025f + 0.012f * modR * modR;

        _lpL1 += cutL * (nl - _lpL1);
        _lpR1 += cutR * (nr - _lpR1);

        float ampL = (0.3f + 0.7f * modL * modL) * gain;
        float ampR = (0.3f + 0.7f * modR * modR) * gain;
        float lowL = _lpL1 * 7.0f;
        float lowR = _lpR1 * 7.0f;
        float airL = (nl - _lpL1) * 0.045f;
        float airR = (nr - _lpR1) * 0.045f;

        l = (lowL + airL) * ampL;
        r = (lowR + airR) * ampR;
    }

    private void GenerateWater(out float l, out float r)
    {
        float nl = NextNoise(ref _rngL);
        float nr = NextNoise(ref _rngR);

        _phL += Dt * TwoPi * 0.16f;
        _phR += Dt * TwoPi * 0.13f;
        float waveL = 0.5f + 0.5f * MathF.Sin(_phL + 0.4f * MathF.Sin(_phL * 0.47f));
        float waveR = 0.5f + 0.5f * MathF.Sin(_phR + 0.4f * MathF.Sin(_phR * 0.53f + 1.2f));

        float cutL = 0.013f + 0.017f * waveL;
        float cutR = 0.013f + 0.017f * waveR;
        _lpL1 += cutL * (nl - _lpL1);
        _lpR1 += cutR * (nr - _lpR1);
        _lpL2 += cutL * (_lpL1 - _lpL2);
        _lpR2 += cutR * (_lpR1 - _lpR2);

        float lapL = _lpL1 * waveL * waveL * 11f;
        float lapR = _lpR1 * waveR * waveR * 11f;

        _eventL -= Dt;
        if (_eventL <= 0f)
        {
            _eventL = 0.5f + (NextNoise(ref _rngE) + 1f) * 1.1f;
            _dropEnvL = 0.55f;
            _dropFreqL = 620f + (NextNoise(ref _rngE) + 1f) * 520f;
            _dropPhaseL = 0f;
        }

        _eventR -= Dt;
        if (_eventR <= 0f)
        {
            _eventR = 0.6f + (NextNoise(ref _rngE) + 1f) * 1.2f;
            _dropEnvR = 0.5f;
            _dropFreqR = 700f + (NextNoise(ref _rngE) + 1f) * 560f;
            _dropPhaseR = 0f;
        }

        float dropL = 0f, dropR = 0f;
        if (_dropEnvL > 0.001f)
        {
            _dropPhaseL += Dt * TwoPi * _dropFreqL;
            dropL = MathF.Sin(_dropPhaseL) * _dropEnvL;
            _dropEnvL *= MathF.Exp(-Dt * 28f);
        }

        if (_dropEnvR > 0.001f)
        {
            _dropPhaseR += Dt * TwoPi * _dropFreqR;
            dropR = MathF.Sin(_dropPhaseR) * _dropEnvR;
            _dropEnvR *= MathF.Exp(-Dt * 26f);
        }

        l = lapL + dropL * 0.35f;
        r = lapR + dropR * 0.35f;
    }

    private void GenerateForestExtra(ref float l, ref float r)
    {
        float nl = NextNoise(ref _rngE);
        float nr = NextNoise(ref _rngE);

        _lpHL1 += 0.35f * (nl - _lpHL1);
        _lpHR1 += 0.35f * (nr - _lpHR1);

        _phX += Dt * TwoPi * 0.21f;
        float flutL = MathF.Max(0f, MathF.Sin(_phX * 3.1f));
        float flutR = MathF.Max(0f, MathF.Sin(_phX * 2.6f + 1.2f));
        l += (nl - _lpHL1) * flutL * flutL * 0.05f;
        r += (nr - _lpHR1) * flutR * flutR * 0.045f;

        _birdTimer -= Dt;
        if (_birdTimer <= 0f && _birdNotesLeft <= 0 && _birdElapsed <= 0f)
        {
            _birdTimer = 5.5f + (NextNoise(ref _rngE) + 1f) * 5.0f;
            _birdNotesLeft = 1 + (int)((NextNoise(ref _rngE) + 1f) * 1.4f);
            _birdFreq = 2200f + (NextNoise(ref _rngE) + 1f) * 700f;
            _birdPhase = 0f;
            _birdElapsed = 0f;
            _birdNoteDur = 0.07f + (NextNoise(ref _rngE) + 1f) * 0.05f;
            _birdGap = 0.02f;
        }

        if (_birdNotesLeft > 0)
        {
            if (_birdElapsed <= 0f && _birdGap > 0f)
            {
                _birdGap -= Dt;
            }
            else
            {
                _birdElapsed += Dt;
                float prog = _birdElapsed / _birdNoteDur;
                if (prog >= 1f)
                {
                    _birdElapsed = 0f;
                    _birdNotesLeft--;
                    _birdGap = 0.06f;
                    _birdFreq *= 1.06f;
                }
                else
                {
                    float glide = 1f + 0.35f * MathF.Sin(prog * MathF.PI) + 0.08f * MathF.Sin(prog * TwoPi * 2f);
                    _birdPhase += Dt * TwoPi * _birdFreq * glide;
                    float env = MathF.Sin(prog * MathF.PI);
                    env = env * env * 0.055f;
                    float s = MathF.Sin(_birdPhase) * env;
                    l += s;
                    r += s * 0.85f;
                }
            }
        }
    }

    private void GenerateFire(out float l, out float r)
    {
        float nl = NextNoise(ref _rngL);
        float nr = NextNoise(ref _rngR);

        _lpL1 += 0.02f * (nl - _lpL1);
        _lpR1 += 0.02f * (nr - _lpR1);

        _phL += Dt * TwoPi * 0.32f;
        float flick = 0.75f + 0.25f * MathF.Sin(_phL) + 0.12f * NextNoise(ref _rngE);
        if (flick < 0.3f) flick = 0.3f;

        float roarL = _lpL1 * flick * 8.5f;
        float roarR = _lpR1 * flick * 8.5f;
        float hissL = (nl - _lpL1) * 0.025f;
        float hissR = (nr - _lpR1) * 0.025f;

        _eventL -= Dt;
        if (_eventL <= 0f)
        {
            _eventL = 0.03f + (NextNoise(ref _rngE) + 1f) * 0.16f;
            _crackleEnvL = 0.25f + (NextNoise(ref _rngE) + 1f) * 0.45f;
            _crackleDecayL = 0.006f + (NextNoise(ref _rngE) + 1f) * 0.02f;
        }

        _eventR -= Dt;
        if (_eventR <= 0f)
        {
            _eventR = 0.03f + (NextNoise(ref _rngE) + 1f) * 0.17f;
            _crackleEnvR = 0.25f + (NextNoise(ref _rngE) + 1f) * 0.45f;
            _crackleDecayR = 0.006f + (NextNoise(ref _rngE) + 1f) * 0.02f;
        }

        float crackL = 0f, crackR = 0f;
        if (_crackleEnvL > 0.0005f)
        {
            crackL = NextNoise(ref _rngE) * _crackleEnvL;
            _crackleEnvL *= MathF.Exp(-Dt / _crackleDecayL);
        }

        if (_crackleEnvR > 0.0005f)
        {
            crackR = NextNoise(ref _rngE) * _crackleEnvR;
            _crackleEnvR *= MathF.Exp(-Dt / _crackleDecayR);
        }

        l = roarL + hissL + crackL * 0.55f;
        r = roarR + hissR + crackR * 0.55f;
    }
}
