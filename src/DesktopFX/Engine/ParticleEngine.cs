using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using DesktopFX.Models;
using DesktopFX.Services;
using Drawing = System.Drawing;

namespace DesktopFX.Engine;

public sealed class ParticleEngine
{
    private readonly List<Particle> _particles = new();
    private readonly List<Particle> _trails = new();
    private readonly List<Particle> _texts = new();
    private readonly Random _rng = new();
    private IReadOnlyList<SpriteData> _sprites = Array.Empty<SpriteData>();
    private readonly Particle _pet = new();
    private bool _petActive;
    private double _fireworkTimer;
    private double _rippleTimer;
    private double _stormTimer;

    private ThemeDefinition _theme = ThemeCatalog.Get(ThemeKind.Snow);
    private double _time;
    private bool _needsFill = true;
    private double _lastWidth;
    private double _lastHeight;
    private double _lastCursorX;
    private double _lastCursorY;
    private bool _hasLastCursor;

    public IReadOnlyList<Particle> Particles => _particles;
    public IReadOnlyList<Particle> Trails => _trails;
    public IReadOnlyList<Particle> Texts => _texts;

    /// <summary>按住左键拖拽时加强光带。</summary>
    public bool TrailBoost { get; set; }
    public ThemeDefinition Theme => _theme;
    public Particle? Pet => _petActive ? _pet : null;

    /// <summary>电池省电模式下的密度倍率。</summary>
    public double DensityScale { get; set; } = 1.0;

    /// <summary>显示器独立密度(为 null 时使用全局密度)。</summary>
    public int? DensityOverride { get; set; }

    public void SetSprites(IReadOnlyList<SpriteData> sprites)
    {
        _sprites = sprites ?? Array.Empty<SpriteData>();
    }

    public void Reset(ThemeKind kind)
    {
        _theme = ThemeCatalog.Get(kind);
        _particles.Clear();
        _trails.Clear();
        _texts.Clear();
        _needsFill = true;
        _hasLastCursor = false;
        _petActive = false;
        _fireworkTimer = 0;
        _rippleTimer = 0;
        _stormTimer = 0;
        _time = 0;
    }

    public void Update(double dt, AppSettings settings, double width, double height, CursorInfo cursor)
    {
        if (width <= 1 || height <= 1) return;

        if (Math.Abs(width - _lastWidth) > 1 || Math.Abs(height - _lastHeight) > 1)
        {
            _lastWidth = width;
            _lastHeight = height;
            _needsFill = true;
        }

        _time += dt;

        // 主开关只控制飘落粒子;鼠标轨迹由 TrailEnabled 独立控制
        if (settings.Enabled)
        {
            if (_theme.Bursty)
            {
                _needsFill = false;
                UpdateFireworks(dt, settings, width, height);
            }
            else if (_theme.Ripple)
            {
                _needsFill = false;
                UpdateRipples(dt, settings, width, height);
            }
            else
            {
                if (_needsFill)
                {
                    FillInitial(settings, width, height);
                    _needsFill = false;
                }

                EnsurePopulation(dt, settings, width, height);
                UpdateAmbient(dt, settings, width, height);

                if (_theme.Storm)
                {
                    UpdateStorm(dt, width, height);
                }
            }
        }
        else
        {
            if (_particles.Count > 0) _particles.Clear();
            _needsFill = true;
        }

        UpdateTrails(dt);
        UpdateTexts(dt);
        EmitTrail(dt, settings, cursor);
        UpdatePet(dt, settings, cursor);
    }

    private void UpdateTexts(double dt)
    {
        for (int i = _texts.Count - 1; i >= 0; i--)
        {
            Particle p = _texts[i];
            p.Life -= dt;
            if (p.Life <= 0)
            {
                _texts.RemoveAt(i);
                continue;
            }

            double progress = 1.0 - p.Life / p.MaxLife;
            double fadeIn = Math.Min(1.0, progress * 8.0);
            double fadeOut = Math.Min(1.0, p.Life / Math.Max(0.001, p.MaxLife) * 2.5);
            p.Alpha = p.BaseAlpha * Math.Min(fadeIn, fadeOut);
            p.X += p.VX * dt;
            p.Y += p.VY * dt;
            p.Rotation += p.RotationSpeed * dt;
        }
    }

    private void UpdatePet(double dt, AppSettings settings, CursorInfo cursor)
    {
        if (!settings.PetEnabled || !cursor.Valid)
        {
            _petActive = false;
            return;
        }

        if (!_petActive)
        {
            _petActive = true;
            _pet.X = cursor.X;
            _pet.Y = cursor.Y;
            _pet.VX = 0;
            _pet.VY = 0;
            _pet.Shape = ShapeKind.Glow;
            _pet.Color = _theme.TrailColors.Length > 0 ? _theme.TrailColors[0] : _theme.Colors[0];
            _pet.BaseAlpha = 1.0;
        }

        double dx = cursor.X - _pet.X;
        double dy = cursor.Y - _pet.Y;
        double distance = Math.Sqrt(dx * dx + dy * dy);

        if (distance > 700)
        {
            // 光标瞬移(切屏/锁屏恢复)时直接跟上
            _pet.X = cursor.X;
            _pet.Y = cursor.Y;
            _pet.VX = 0;
            _pet.VY = 0;
        }
        else
        {
            double followScale = Math.Clamp(settings.PetFollowSpeed, 0.3, 3.0);
            double stiffness = 90.0 * followScale;
            double damping = 14.0 * followScale;
            _pet.VX += (dx * stiffness - _pet.VX * damping) * dt;
            _pet.VY += (dy * stiffness - _pet.VY * damping) * dt;
            _pet.X += _pet.VX * dt;
            _pet.Y += _pet.VY * dt;
        }

        double opacity = Math.Clamp(settings.PetOpacity, 0.1, 1.0);
        _pet.Size = Math.Max(3.0, settings.PetSize * 0.45);
        _pet.Alpha = (0.75 + 0.25 * Math.Sin(_time * 5.0)) * opacity;
        _pet.Rotation += dt * 1.5;

        double speed = Math.Sqrt(_pet.VX * _pet.VX + _pet.VY * _pet.VY);
        double trailChance = 0.35 * Math.Clamp(settings.PetTrailAmount, 0.2, 3.0);
        if (speed > 80 && _rng.NextDouble() < Math.Min(1.0, trailChance))
        {
            SpawnPetTrail(opacity);
        }
    }

    private void SpawnPetTrail(double opacity)
    {
        if (_trails.Count > 850) return;

        double life = Rand(0.3, 0.6);
        _trails.Add(new Particle
        {
            X = _pet.X + Rand(-2, 2),
            Y = _pet.Y + Rand(-2, 2),
            VX = Rand(-12, 12),
            VY = Rand(-12, 12),
            Size = Math.Max(1.2, _pet.Size * 0.4),
            Color = _pet.Color,
            Shape = _theme.TrailShape,
            BaseAlpha = 0.6 * opacity,
            Alpha = 0.6 * opacity,
            Life = life,
            MaxLife = life,
            IsTrail = true,
            Phase = Rand(0, Math.PI * 2),
            PhaseSpeed = Rand(1, 3),
            Rotation = Rand(0, Math.PI * 2),
            RotationSpeed = Rand(-3, 3),
        });
    }

    private void FillInitial(AppSettings settings, double width, double height)
    {
        _particles.Clear();
        int count = TargetCount(settings);
        for (int i = 0; i < count; i++)
        {
            _particles.Add(CreateParticle(settings, width, height, initial: true));
        }
    }

    private int TargetCount(AppSettings settings)
    {
        int baseDensity = DensityOverride ?? settings.Density;
        double scaled = baseDensity * _theme.DensityMultiplier * Math.Clamp(DensityScale, 0.1, 2.0);
        return Math.Clamp((int)Math.Round(scaled), 0, 1200);
    }

    private Particle CreateParticle(AppSettings settings, double width, double height, bool initial)
    {
        var theme = _theme;

        double x;
        double y;
        if (initial)
        {
            x = Rand(-20, width + 20);
            y = Rand(-20, height + 20);
        }
        else
        {
            SpawnEdge(settings, width, height, theme, out x, out y);
        }

        bool useSprite = settings.UseCustomParticles && _sprites.Count > 0;
        SpriteData? sprite = useSprite ? _sprites[_rng.Next(_sprites.Count)] : null;
        double size = useSprite
            ? settings.SpriteSize * 0.5 * Rand(0.8, 1.2)
            : Rand(theme.MinSize, theme.MaxSize);
        ShapeKind shape = useSprite ? ShapeKind.Sprite : theme.Shape;

        return new Particle
        {
            X = x,
            Y = y,
            Size = size,
            Color = theme.Colors[_rng.Next(theme.Colors.Length)],
            Shape = shape,
            Sprite = sprite,
            BaseSpeed = Rand(theme.MinSpeed, theme.MaxSpeed),
            WobbleAmp = Rand(theme.WobbleMin, theme.WobbleMax),
            Phase = Rand(0, Math.PI * 2),
            PhaseSpeed = Rand(theme.WobbleFreqMin, theme.WobbleFreqMax),
            Rotation = theme.FixedRotation ?? Rand(0, Math.PI * 2),
            RotationSpeed = Rand(-theme.RotationSpeed, theme.RotationSpeed),
            BaseAlpha = Rand(theme.AlphaMin, theme.AlphaMax),
            Alpha = 1,
            Life = double.PositiveInfinity,
            MaxLife = double.PositiveInfinity,
        };
    }

    private void SpawnEdge(AppSettings settings, double width, double height, ThemeDefinition theme,
        out double x, out double y)
    {
        const double margin = 40;

        if (theme.Motion == MotionMode.Drift || theme.Motion == MotionMode.Vortex)
        {
            x = Rand(0, width);
            y = Rand(0, height);
            return;
        }

        double angle = settings.WindAngle * Math.PI / 180.0;
        double dx = Math.Sin(angle);
        double dy = Math.Cos(angle);

        if (theme.Motion == MotionMode.Rise)
        {
            dx = -dx;
            dy = -dy;
        }

        double horizontal = Math.Abs(dx);
        if (horizontal > 0.35 && _rng.NextDouble() < horizontal * 0.7)
        {
            // 从迎风侧进入
            x = dx > 0 ? -margin : width + margin;
            y = Rand(-margin, height + margin);
        }
        else
        {
            x = Rand(-margin, width + margin);
            y = dy >= 0 ? -margin : height + margin;
        }
    }

    private void EnsurePopulation(double dt, AppSettings settings, double width, double height)
    {
        int target = TargetCount(settings);
        int deficit = target - _particles.Count;
        if (deficit <= 0) return;

        // 每帧最多补一批,避免卡顿;初始填充由 FillInitial 完成。
        int burst = Math.Max(1, (int)Math.Ceiling(target * 2.0 * dt));
        int spawn = Math.Min(deficit, burst);
        for (int i = 0; i < spawn; i++)
        {
            _particles.Add(CreateParticle(settings, width, height, initial: false));
        }
    }

    private void UpdateAmbient(double dt, AppSettings settings, double width, double height)
    {
        double angle = settings.WindAngle * Math.PI / 180.0;
        double dirX = Math.Sin(angle);
        double dirY = Math.Cos(angle);
        double speedMul = Math.Clamp(settings.Speed, 0.05, 5.0);
        const double margin = 120;

        for (int i = _particles.Count - 1; i >= 0; i--)
        {
            var p = _particles[i];

            // 闪电/闪光等限时粒子:原地淡出,不做常规运动
            if (!double.IsPositiveInfinity(p.Life))
            {
                p.Life -= dt;
                if (p.Life <= 0)
                {
                    _particles.RemoveAt(i);
                    continue;
                }

                p.Alpha = p.BaseAlpha * (p.Life / p.MaxLife);
                p.Rotation += p.RotationSpeed * dt;

                if (p.Shape == ShapeKind.Ring && p.BaseSpeed > 0)
                {
                    double progress = 1.0 - p.Life / p.MaxLife;
                    p.Size = 2.0 + (p.BaseSpeed - 2.0) * progress;
                }

                continue;
            }

            double speed = p.BaseSpeed * speedMul;
            double wobble = Math.Sin(_time * p.PhaseSpeed + p.Phase) * p.WobbleAmp * speedMul;
            double perpX = -dirY;
            double perpY = dirX;

            switch (_theme.Motion)
            {
                case MotionMode.Rise:
                    p.VX = -dirX * speed + perpX * wobble;
                    p.VY = -dirY * speed + perpY * wobble;
                    break;

                case MotionMode.Drift:
                    double wanderAngle = _time * p.PhaseSpeed * 0.6 + p.Phase;
                    p.VX = Math.Cos(wanderAngle) * speed + dirX * 6.0;
                    p.VY = Math.Sin(wanderAngle) * speed + dirY * 6.0;
                    break;

                case MotionMode.Vortex:
                    double orbitX = p.X - width * 0.5;
                    double orbitY = p.Y - height * 0.5;
                    double orbitDistance = Math.Sqrt(orbitX * orbitX + orbitY * orbitY);
                    if (orbitDistance < 1.0)
                    {
                        p.VX = speed;
                        p.VY = 0;
                    }
                    else
                    {
                        double nx = orbitX / orbitDistance;
                        double ny = orbitY / orbitDistance;
                        double radial = (p.WobbleAmp - orbitDistance) * 1.2;
                        p.VX = -ny * speed + nx * radial;
                        p.VY = nx * speed + ny * radial;
                    }

                    break;

                default:
                    p.VX = dirX * speed + perpX * wobble;
                    p.VY = dirY * speed + perpY * wobble;
                    break;
            }

            p.X += p.VX * dt;
            p.Y += p.VY * dt;
            p.Rotation += p.RotationSpeed * dt;
            p.Flap = 0.25 + 0.75 * Math.Abs(Math.Sin(_time * 7.0 + p.Phase));

            if (p.Shape == ShapeKind.Butterfly && Math.Abs(p.VX) + Math.Abs(p.VY) > 0.1)
            {
                p.Rotation = Math.Atan2(p.VY, p.VX) - Math.PI / 2.0;
            }

            if (_theme.Blink)
            {
                double blink = 0.5 + 0.5 * Math.Sin(_time * p.PhaseSpeed * 1.8 + p.Phase);
                p.Alpha = p.BaseAlpha * (0.18 + 0.82 * blink);
            }
            else
            {
                p.Alpha = p.BaseAlpha;
            }

            if (p.X < -margin || p.X > width + margin || p.Y < -margin || p.Y > height + margin)
            {
                _particles.RemoveAt(i);
            }
        }
    }

    private void UpdateFireworks(double dt, AppSettings settings, double width, double height)
    {
        _fireworkTimer -= dt;
        if (_fireworkTimer <= 0)
        {
            SpawnFirework(settings, width, height);
            _fireworkTimer = Rand(0.65, 1.5);
        }

        for (int i = _particles.Count - 1; i >= 0; i--)
        {
            Particle p = _particles[i];
            p.Life -= dt;

            if (p.Life <= 0)
            {
                _particles.RemoveAt(i);
                continue;
            }

            p.Alpha = p.BaseAlpha * (p.Life / p.MaxLife);
            double drag = Math.Pow(0.35, dt);
            p.VX *= drag;
            p.VY *= drag;
            p.VY += 90.0 * dt;
            p.X += p.VX * dt;
            p.Y += p.VY * dt;
            p.Rotation += p.RotationSpeed * dt;
            p.Flap = 1.0;

            if (p.X < -120 || p.X > width + 120 || p.Y < -120 || p.Y > height + 120)
            {
                _particles.RemoveAt(i);
            }
        }
    }

    private void UpdateStorm(double dt, double width, double height)
    {
        _stormTimer -= dt;
        if (_stormTimer > 0) return;

        _stormTimer = Rand(2.2, 4.5);

        double x = Rand(width * 0.12, width * 0.88);
        double length = Rand(height * 0.55, height * 0.9);
        const double boltLife = 0.32;

        _particles.Add(new Particle
        {
            X = x,
            Y = -20,
            Size = length,
            Color = 0xFFF2F7FF,
            Shape = ShapeKind.Bolt,
            BaseAlpha = 1,
            Alpha = 1,
            Life = boltLife,
            MaxLife = boltLife,
            Phase = Rand(0, Math.PI * 2),
            RotationSpeed = 0,
            Flap = 1,
        });

        const double flashLife = 0.16;
        _particles.Add(new Particle
        {
            X = x,
            Y = Rand(height * 0.25, height * 0.55),
            Size = 120,
            Color = 0xFFFFFFFF,
            Shape = ShapeKind.Glow,
            BaseAlpha = 0.5,
            Alpha = 1,
            Life = flashLife,
            MaxLife = flashLife,
            Phase = 0,
            Flap = 1,
        });
    }

    private void UpdateRipples(double dt, AppSettings settings, double width, double height)
    {
        _rippleTimer -= dt;
        if (_rippleTimer <= 0)
        {
            int count = 1 + Math.Clamp(TargetCount(settings) / 220, 0, 2);
            for (int i = 0; i < count; i++)
            {
                SpawnRipple(width, height);
            }

            _rippleTimer = Rand(0.25, 0.65);
        }

        for (int i = _particles.Count - 1; i >= 0; i--)
        {
            Particle p = _particles[i];
            p.Life -= dt;

            if (p.Life <= 0)
            {
                _particles.RemoveAt(i);
                continue;
            }

            double progress = 1 - p.Life / p.MaxLife;
            p.Size = 1.5 + (p.BaseSpeed - 1.5) * progress;
            p.Alpha = p.BaseAlpha * (1 - progress) * (1 - progress);
            p.Rotation = 0;
        }
    }

    private void SpawnRipple(double width, double height)
    {
        double maxRadius = Rand(_theme.MinSize, _theme.MaxSize);
        double life = Rand(1.2, 2.4);
        uint color = _theme.Colors[_rng.Next(_theme.Colors.Length)];

        _particles.Add(new Particle
        {
            X = Rand(width * 0.1, width * 0.9),
            Y = Rand(height * 0.1, height * 0.9),
            Size = 1.5,
            BaseSpeed = maxRadius,
            Color = color,
            Shape = ShapeKind.Ring,
            BaseAlpha = Rand(_theme.AlphaMin, _theme.AlphaMax),
            Alpha = 1,
            Life = life,
            MaxLife = life,
            Rotation = 0,
        });
    }

    private void SpawnFirework(AppSettings settings, double width, double height)
    {
        int count = Math.Clamp(TargetCount(settings) / 3, 16, 80);
        double centerX = Rand(width * 0.15, width * 0.85);
        double centerY = Rand(height * 0.15, height * 0.55);
        uint primary = _theme.Colors[_rng.Next(_theme.Colors.Length)];
        uint secondary = _theme.Colors[_rng.Next(_theme.Colors.Length)];

        for (int i = 0; i < count; i++)
        {
            double angle = i * Math.PI * 2.0 / count + Rand(-0.06, 0.06);
            double speed = Rand(60, 240);
            double life = Rand(1.0, 2.0);
            double size = Rand(_theme.MinSize, _theme.MaxSize);
            uint color = _rng.NextDouble() < 0.75 ? primary : secondary;

            _particles.Add(new Particle
            {
                X = centerX,
                Y = centerY,
                VX = Math.Cos(angle) * speed,
                VY = Math.Sin(angle) * speed,
                Size = size,
                Color = color,
                Shape = _theme.Shape,
                BaseAlpha = 1,
                Alpha = 1,
                Life = life,
                MaxLife = life,
                Phase = Rand(0, Math.PI * 2),
                PhaseSpeed = Rand(1, 3),
                Rotation = Rand(0, Math.PI * 2),
                RotationSpeed = Rand(-6, 6),
                Flap = 1,
            });
        }
    }

    private void EmitTrail(double dt, AppSettings settings, CursorInfo cursor)
    {
        if (!settings.TrailEnabled || !cursor.Valid)
        {
            _hasLastCursor = false;
            return;
        }

        if (!_hasLastCursor)
        {
            _lastCursorX = cursor.X;
            _lastCursorY = cursor.Y;
            _hasLastCursor = true;
            return;
        }

        double dx = cursor.X - _lastCursorX;
        double dy = cursor.Y - _lastCursorY;
        double distance = Math.Sqrt(dx * dx + dy * dy);

        if (distance < 2.5)
        {
            _lastCursorX = cursor.X;
            _lastCursorY = cursor.Y;
            return;
        }

        double speed = dt > 0.0001 ? distance / dt : 0;
        double density = Math.Clamp(settings.TrailDensity, 0.2, 3.0) * (TrailBoost ? 2.0 : 1.0);
        int steps = Math.Clamp((int)Math.Round(distance / 6.0 * density), 1, 40);

        for (int i = 0; i < steps; i++)
        {
            double f = (i + 1) / (double)steps;
            double px = _lastCursorX + dx * f;
            double py = _lastCursorY + dy * f;
            SpawnTrailParticle(settings, px, py, dx / distance * speed, dy / distance * speed);
        }

        _lastCursorX = cursor.X;
        _lastCursorY = cursor.Y;
    }

    private void SpawnTrailParticle(AppSettings settings, double x, double y, double vx, double vy)
    {
        if (_trails.Count > 800) _trails.RemoveAt(0);

        var theme = _theme;
        double life = Rand(0.35, 0.75) * Math.Clamp(settings.TrailLife, 0.3, 2.0);
        double opacity = Math.Clamp(settings.TrailOpacity, 0.1, 1.0);
        double size = Rand(theme.MinSize, theme.MaxSize) * 0.9 * Math.Clamp(settings.TrailSize, 0.2, 3.0);
        uint color = theme.TrailColors.Length > 0
            ? theme.TrailColors[_rng.Next(theme.TrailColors.Length)]
            : theme.Colors[0];

        _trails.Add(new Particle
        {
            X = x + Rand(-2, 2),
            Y = y + Rand(-2, 2),
            VX = vx * 0.04 + Rand(-12, 12),
            VY = vy * 0.04 + Rand(-12, 12),
            Size = size,
            Color = color,
            Shape = theme.TrailShape,
            BaseAlpha = Rand(0.55, 1.0) * opacity,
            Alpha = 1,
            Life = life,
            MaxLife = life,
            IsTrail = true,
            Phase = Rand(0, Math.PI * 2),
            PhaseSpeed = Rand(1, 3),
            Rotation = Rand(0, Math.PI * 2),
            RotationSpeed = Rand(-3, 3),
        });
    }

    private void UpdateTrails(double dt)
    {
        for (int i = _trails.Count - 1; i >= 0; i--)
        {
            var p = _trails[i];
            p.Life -= dt;
            if (p.Life <= 0)
            {
                _trails.RemoveAt(i);
                continue;
            }

            double drag = Math.Pow(0.02, dt);
            p.VX *= drag;
            p.VY *= drag;
            p.VY += 30 * dt;

            p.X += p.VX * dt;
            p.Y += p.VY * dt;
            p.Rotation += p.RotationSpeed * dt;
            p.Alpha = p.BaseAlpha * (p.Life / p.MaxLife);
        }
    }

    /// <summary>鼠标按下时的粒子爆发。</summary>
    public void SpawnClickBurst(CursorInfo cursor, double strength, AppSettings settings)
    {
        if (!cursor.Valid) return;

        var theme = _theme;
        double countScale = Math.Clamp(settings.ClickBurstCount, 0.2, 3.0);
        double sizeScale = Math.Clamp(settings.ClickBurstSize, 0.3, 3.0);
        double speedScale = Math.Clamp(settings.ClickBurstSpeed, 0.3, 3.0);
        double lifeScale = Math.Clamp(settings.ClickBurstLife, 0.3, 2.0);
        int count = Math.Clamp((int)Math.Round(26 * strength * countScale), 4, 240);

        for (int i = 0; i < count; i++)
        {
            double angle = i * Math.PI * 2.0 / count + Rand(-0.18, 0.18);
            double speed = Rand(80, 260) * Math.Clamp(strength, 0.6, 2.0) * speedScale;
            double life = Rand(0.45, 0.95) * lifeScale;
            double size = Rand(theme.MinSize, theme.MaxSize) * 1.05 * sizeScale;
            uint color = theme.TrailColors.Length > 0
                ? theme.TrailColors[_rng.Next(theme.TrailColors.Length)]
                : theme.Colors[0];

            _trails.Add(new Particle
            {
                X = cursor.X + Rand(-2, 2),
                Y = cursor.Y + Rand(-2, 2),
                VX = Math.Cos(angle) * speed,
                VY = Math.Sin(angle) * speed,
                Size = size,
                Color = color,
                Shape = theme.TrailShape,
                BaseAlpha = Rand(0.7, 1.0),
                Alpha = 1,
                Life = life,
                MaxLife = life,
                IsTrail = true,
                Phase = Rand(0, Math.PI * 2),
                PhaseSpeed = Rand(1, 3),
                Rotation = Rand(0, Math.PI * 2),
                RotationSpeed = Rand(-4, 4),
            });
        }

        if (_trails.Count > 900)
        {
            _trails.RemoveRange(0, _trails.Count - 900);
        }
    }

    /// <summary>双击桌面:在光标处放出一发大烟花。</summary>
    public void SpawnDoubleClickBurst(CursorInfo cursor, AppSettings settings)
    {
        if (!cursor.Valid) return;

        var theme = _theme;
        int count = Math.Clamp(
            (int)Math.Round(110 * Math.Clamp(settings.ClickBurstCount, 0.2, 3.0)), 40, 280);
        double speedScale = Math.Clamp(settings.ClickBurstSpeed, 0.3, 3.0);
        double sizeScale = Math.Clamp(settings.ClickBurstSize, 0.3, 3.0);
        double lifeScale = Math.Clamp(settings.ClickBurstLife, 0.3, 2.0);

        for (int i = 0; i < count; i++)
        {
            double angle = i * Math.PI * 2.0 / count + Rand(-0.08, 0.08);
            double speed = Rand(120, 340) * speedScale;
            double life = Rand(0.8, 1.6) * lifeScale;
            double size = Rand(theme.MinSize, theme.MaxSize) * 1.5 * sizeScale;
            uint color = theme.Colors[_rng.Next(theme.Colors.Length)];

            _trails.Add(new Particle
            {
                X = cursor.X + Rand(-3, 3),
                Y = cursor.Y + Rand(-3, 3),
                VX = Math.Cos(angle) * speed,
                VY = Math.Sin(angle) * speed,
                Size = size,
                Color = color,
                Shape = theme.TrailShape,
                BaseAlpha = Rand(0.75, 1.0),
                Alpha = 1,
                Life = life,
                MaxLife = life,
                IsTrail = true,
                Phase = Rand(0, Math.PI * 2),
                PhaseSpeed = Rand(1, 3),
                Rotation = Rand(0, Math.PI * 2),
                RotationSpeed = Rand(-5, 5),
            });
        }

        if (_trails.Count > 900)
        {
            _trails.RemoveRange(0, _trails.Count - 900);
        }
    }

    /// <summary>右键点击:在光标处扩散几圈涟漪。</summary>
    public void SpawnRightClickRipple(CursorInfo cursor, AppSettings settings)
    {
        if (!cursor.Valid) return;

        double sizeScale = Math.Clamp(settings.ClickBurstSize, 0.3, 3.0);
        double lifeScale = Math.Clamp(settings.ClickBurstLife, 0.3, 2.0);

        for (int i = 0; i < 3; i++)
        {
            double life = Rand(0.9, 1.4) * lifeScale;
            uint color = _theme.TrailColors.Length > 0
                ? _theme.TrailColors[_rng.Next(_theme.TrailColors.Length)]
                : _theme.Colors[0];

            _particles.Add(new Particle
            {
                X = cursor.X,
                Y = cursor.Y,
                Size = 2,
                BaseSpeed = Rand(90, 200) * sizeScale,
                Color = color,
                Shape = ShapeKind.Ring,
                BaseAlpha = 0.75,
                Alpha = 1,
                Life = life,
                MaxLife = life,
            });
        }
    }

    /// <summary>用粒子在桌面中央拼出文字,约 3-4 秒后消散。</summary>
    public void SpawnText(string text, AppSettings settings, double width, double height)
    {
        if (string.IsNullOrWhiteSpace(text) || width < 40 || height < 40) return;

        text = text.Trim();
        if (text.Length > 30) text = text[..30];

        try
        {
            int bmpW = Math.Clamp((int)Math.Round(width * 0.8), 64, 1200);
            int bmpH = Math.Clamp((int)Math.Round(height * 0.35), 64, 480);

            using var bmp = new Drawing.Bitmap(bmpW, bmpH);
            float fontSize = Math.Min(bmpH * 0.6f, 120f);
            Drawing.SizeF measured;

            using (var g = Drawing.Graphics.FromImage(bmp))
            {
                g.Clear(Drawing.Color.Transparent);
                g.SmoothingMode = Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.TextRenderingHint = Drawing.Text.TextRenderingHint.AntiAliasGridFit;

                Drawing.Font font;
                while (true)
                {
                    font = new Drawing.Font("Microsoft YaHei UI", fontSize,
                        Drawing.FontStyle.Bold, Drawing.GraphicsUnit.Pixel);
                    measured = g.MeasureString(text, font);
                    if (measured.Width <= bmpW * 0.92f || fontSize <= 14f) break;
                    font.Dispose();
                    fontSize *= 0.85f;
                }

                using (font)
                using (var brush = new Drawing.SolidBrush(Drawing.Color.White))
                {
                    g.DrawString(text, font, brush,
                        (bmpW - measured.Width) / 2f, (bmpH - measured.Height) / 2f);
                }
            }

            var data = bmp.LockBits(
                new Drawing.Rectangle(0, 0, bmpW, bmpH),
                Drawing.Imaging.ImageLockMode.ReadOnly,
                Drawing.Imaging.PixelFormat.Format32bppArgb);

            try
            {
                int stride = data.Stride / 4;
                var pixels = new int[stride * bmpH];
                Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);

                var points = new List<(int X, int Y)>();
                const int step = 3;

                for (int y = 0; y < bmpH; y += step)
                {
                    int row = y * stride;
                    for (int x = 0; x < bmpW; x += step)
                    {
                        if (((pixels[row + x] >> 24) & 0xFF) > 96)
                        {
                            points.Add((x, y));
                        }
                    }
                }

                if (points.Count == 0) return;

                int skip = Math.Max(1, points.Count / 3200);
                double originX = width / 2.0 - bmpW / 2.0;
                double originY = height / 2.0 - bmpH / 2.0;

                for (int i = 0; i < points.Count; i += skip)
                {
                    (int px, int py) = points[i];
                    double life = Rand(3.0, 3.8);

                    _texts.Add(new Particle
                    {
                        X = originX + px + Rand(-1.5, 1.5),
                        Y = originY + py + Rand(-1.5, 1.5),
                        VX = Rand(-5, 5),
                        VY = Rand(-8, 8),
                        Size = Rand(1.6, 2.8),
                        Color = _theme.Colors[_rng.Next(_theme.Colors.Length)],
                        Shape = ShapeKind.Dot,
                        BaseAlpha = 0.9,
                        Alpha = 0,
                        Life = life,
                        MaxLife = life,
                        RotationSpeed = Rand(-1.5, 1.5),
                    });
                }

                if (_texts.Count > 3600)
                {
                    _texts.RemoveRange(0, _texts.Count - 3600);
                }
            }
            finally
            {
                bmp.UnlockBits(data);
            }
        }
        catch (Exception ex)
        {
            Log.Write(ex);
        }
    }

    /// <summary>音乐节拍脉冲:在屏幕随机位置炸开粒子。</summary>
    public void Pulse(double strength, AppSettings settings)
    {
        if (_lastWidth < 2 || _lastHeight < 2) return;

        strength = Math.Clamp(strength, 0.3, 3.0);
        int bursts = strength > 1.4 ? 3 : 2;

        double countScale = Math.Clamp(settings.MusicBurstCount, 0.2, 3.0);
        double sizeScale = Math.Clamp(settings.MusicBurstSize, 0.3, 3.0);
        double lifeScale = Math.Clamp(settings.MusicBurstLife, 0.3, 2.0);

        for (int burst = 0; burst < bursts; burst++)
        {
            double centerX = Rand(0, _lastWidth);
            double centerY = Rand(0, _lastHeight);
            int count = Math.Clamp((int)Math.Round(14 * strength * countScale), 4, 132);

            for (int i = 0; i < count; i++)
            {
                double angle = Rand(0, Math.PI * 2);
                double speed = Rand(40, 180) * strength;
                double life = Rand(0.5, 1.0) * lifeScale;
                double size = Rand(_theme.MinSize, _theme.MaxSize) * 1.1 * sizeScale;
                uint color = _theme.TrailColors.Length > 0
                    ? _theme.TrailColors[_rng.Next(_theme.TrailColors.Length)]
                    : _theme.Colors[0];

                _trails.Add(new Particle
                {
                    X = centerX + Rand(-4, 4),
                    Y = centerY + Rand(-4, 4),
                    VX = Math.Cos(angle) * speed,
                    VY = Math.Sin(angle) * speed,
                    Size = size,
                    Color = color,
                    Shape = _theme.TrailShape,
                    BaseAlpha = Rand(0.65, 1.0),
                    Alpha = 1,
                    Life = life,
                    MaxLife = life,
                    IsTrail = true,
                    Phase = Rand(0, Math.PI * 2),
                    PhaseSpeed = Rand(1, 3),
                    Rotation = Rand(0, Math.PI * 2),
                    RotationSpeed = Rand(-4, 4),
                });
            }
        }

        if (_trails.Count > 900)
        {
            _trails.RemoveRange(0, _trails.Count - 900);
        }
    }

    private double Rand(double min, double max) => min + _rng.NextDouble() * (max - min);
}
