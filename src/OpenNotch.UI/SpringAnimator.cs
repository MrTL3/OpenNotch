// SPDX-License-Identifier: MPL-2.0
using System.Diagnostics;
using System.Windows;
using System.Windows.Media;

namespace OpenNotch.UI;

/// <summary>
/// Physical parameters for a damped harmonic oscillator spring (mass normalized to 1.0 by default).
/// </summary>
public readonly record struct SpringConfig(double Stiffness, double Damping, double Mass = 1.0)
{
    public double NaturalFrequency => Math.Sqrt(Math.Max(1e-6, Stiffness) / Math.Max(1e-6, Mass));

    public double DampingRatio => Damping / (2.0 * Math.Sqrt(Math.Max(1e-6, Stiffness) * Math.Max(1e-6, Mass)));

    public double PeriodSeconds => 2.0 * Math.PI / NaturalFrequency;
}

/// <summary>
/// Canonical motion presets from UI_UX_SPECIFICATION.md §4.2.
/// </summary>
public static class SpringPresets
{
    /// <summary>Hover Expand (Idle -> HoverPreview): k=380, c=32, zeta=0.82.</summary>
    public static readonly SpringConfig HoverExpand = new(380.0, 32.0, 1.0);

    /// <summary>Click Expand (Idle/Hover -> ExpandedPanel): k=340, c=31, zeta=0.84.</summary>
    public static readonly SpringConfig ClickExpand = new(340.0, 31.0, 1.0);

    /// <summary>Collapse (any expanded -> Idle): k=460, c=43, zeta=1.00.</summary>
    public static readonly SpringConfig Collapse = new(460.0, 43.0, 1.0);

    /// <summary>Morph Compact (IdleDocked <-> IdleActiveCompact): k=300, c=30, zeta=0.87.</summary>
    public static readonly SpringConfig MorphCompact = new(300.0, 30.0, 1.0);

    /// <summary>HUD Toast In (Idle -> HudOverlay): k=520, c=42, zeta=0.92.</summary>
    public static readonly SpringConfig HudIn = new(520.0, 42.0, 1.0);

    /// <summary>HUD Toast Out (HudOverlay -> Idle): k=440, c=42, zeta=1.00.</summary>
    public static readonly SpringConfig HudOut = new(440.0, 42.0, 1.0);

    /// <summary>Drag &amp; Drop Expand (Idle -> DragDropTarget): k=580, c=48, zeta=1.00.</summary>
    public static readonly SpringConfig DragDrop = new(580.0, 48.0, 1.0);

    /// <summary>HUD level bar tracker: k=650, c=48.</summary>
    public static readonly SpringConfig HudBar = new(650.0, 48.0, 1.0);

    /// <summary>Segmented pill indicator: k=500, c=40.</summary>
    public static readonly SpringConfig TabIndicator = new(500.0, 40.0, 1.0);

    /// <summary>Synced lyrics line scroll: k=240, c=31, zeta=1.00.</summary>
    public static readonly SpringConfig LyricsScroll = new(240.0, 31.0, 1.0);

    // Liquid-droplet viscous staggered springs (width leads slightly, height & concave ears flow with organic elasticity)
    public static readonly SpringConfig DropletExpandWidth = new(315.0, 24.5, 1.0);
    public static readonly SpringConfig DropletExpandHeight = new(225.0, 19.6, 1.0);
    public static readonly SpringConfig DropletExpandLiquid = new(200.0, 18.8, 1.0);
    public static readonly SpringConfig DropletCollapseHeight = new(410.0, 30.5, 1.0);
    public static readonly SpringConfig DropletCollapseWidth = new(310.0, 26.5, 1.0);
}

/// <summary>
/// Deterministic framerate-independent damped spring integrator coupled to WPF CompositionTarget.Rendering.
/// Guarantees 0 FPS idle overhead by unsubscribing immediately once all springs reach equilibrium.
/// Automatically respects Reduced Motion (!SystemParameters.ClientAreaAnimation) and Energy Saver mode.
/// </summary>
public sealed class SpringAnimator : IDisposable
{
    public const double DefaultPositionEpsilon = 0.05;
    public const double DefaultVelocityEpsilon = 0.05;
    private const double MaxDeltaSeconds = 0.05;
    private const double EnergySaverMinIntervalSeconds = 1.0 / 30.0;
    private const double SoftwareRenderMinIntervalSeconds = 1.0 / 60.0;

    private sealed class SpringTrack
    {
        public double Value;
        public double Velocity;
        public double Target;
        public SpringConfig Config;
        public double PositionEpsilon;
        public double VelocityEpsilon;
        public bool IsActive;
    }

    private readonly Dictionary<string, SpringTrack> _tracks = new(StringComparer.Ordinal);
    private readonly Func<bool> _isReducedMotionProvider;
    private bool _isSubscribed;
    private bool _disposed;
    private long _lastTimestamp;
    private double _energySaverAccumulator;

    public SpringAnimator(Func<bool>? isReducedMotionProvider = null)
    {
        _isReducedMotionProvider = isReducedMotionProvider ?? DefaultReducedMotionCheck;
    }

    /// <summary>
    /// Raised on every frame where at least one spring value changed.
    /// </summary>
    public event Action? FrameUpdated;

    /// <summary>
    /// Raised once when all active springs settle into equilibrium and rendering unsubscribes.
    /// </summary>
    public event Action? Settled;

    /// <summary>
    /// Optional explicit override for Reduced Motion (for accessibility preferences or tests).
    /// </summary>
    public bool ForceReducedMotion { get; set; }

    /// <summary>
    /// When true (Windows Energy Saver active), limits animation tick cadence to 30 Hz.
    /// </summary>
    public bool EnergySaverActive { get; set; }

    /// <summary>
    /// True while at least one spring is actively animating.
    /// </summary>
    public bool HasActiveSprings
    {
        get
        {
            foreach (SpringTrack track in _tracks.Values)
            {
                if (track.IsActive)
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>
    /// True when hooked into CompositionTarget.Rendering (always false when idle).
    /// </summary>
    public bool IsSubscribedToRendering => _isSubscribed;

    public bool IsReducedMotionActive => ForceReducedMotion || _isReducedMotionProvider();

    /// <summary>
    /// Immediately sets a spring's value and target with zero velocity (no animation).
    /// </summary>
    public void Snap(string key, double value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (!_tracks.TryGetValue(key, out SpringTrack? track))
        {
            track = new SpringTrack
            {
                Config = SpringPresets.Collapse,
                PositionEpsilon = DefaultPositionEpsilon,
                VelocityEpsilon = DefaultVelocityEpsilon
            };
            _tracks[key] = track;
        }

        track.Value = value;
        track.Target = value;
        track.Velocity = 0.0;
        track.IsActive = false;

        if (!HasActiveSprings)
        {
            UnsubscribeRendering();
        }
    }

    /// <summary>
    /// Animates a named scalar channel toward <paramref name="target"/> while preserving current velocity for interruptibility.
    /// </summary>
    public void SetTarget(
        string key,
        double target,
        SpringConfig config,
        double? initialValue = null,
        double positionEpsilon = DefaultPositionEpsilon,
        double velocityEpsilon = DefaultVelocityEpsilon)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (!_tracks.TryGetValue(key, out SpringTrack? track))
        {
            double start = initialValue ?? target;
            track = new SpringTrack
            {
                Value = start,
                Target = target,
                Velocity = 0.0,
                Config = config,
                PositionEpsilon = positionEpsilon,
                VelocityEpsilon = velocityEpsilon
            };
            _tracks[key] = track;
        }
        else
        {
            if (initialValue.HasValue && !track.IsActive)
            {
                track.Value = initialValue.Value;
                track.Velocity = 0.0;
            }

            track.Target = target;
            track.Config = config;
            track.PositionEpsilon = positionEpsilon;
            track.VelocityEpsilon = velocityEpsilon;
        }

        if (IsReducedMotionActive)
        {
            track.Value = target;
            track.Velocity = 0.0;
            track.IsActive = false;
            FrameUpdated?.Invoke();
            if (!HasActiveSprings)
            {
                UnsubscribeRendering();
                Settled?.Invoke();
            }
            return;
        }

        if (IsAtEquilibrium(track.Value, track.Target, track.Velocity, track.PositionEpsilon, track.VelocityEpsilon))
        {
            track.Value = target;
            track.Velocity = 0.0;
            track.IsActive = false;
            FrameUpdated?.Invoke();
            if (!HasActiveSprings)
            {
                UnsubscribeRendering();
                Settled?.Invoke();
            }
            return;
        }

        track.IsActive = true;
        EnsureSubscribedRendering();
    }

    /// <summary>
    /// Updates multiple spring targets atomically and raises at most one immediate notification under Reduced Motion.
    /// </summary>
    public void SetTargets(
        ReadOnlySpan<(string Key, double Target)> targets,
        SpringConfig config,
        double positionEpsilon = DefaultPositionEpsilon,
        double velocityEpsilon = DefaultVelocityEpsilon)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        bool reduced = IsReducedMotionActive;
        bool anyActivated = false;

        foreach ((string key, double target) in targets)
        {
            if (!_tracks.TryGetValue(key, out SpringTrack? track))
            {
                track = new SpringTrack
                {
                    Value = target,
                    Target = target,
                    Velocity = 0.0,
                    Config = config,
                    PositionEpsilon = positionEpsilon,
                    VelocityEpsilon = velocityEpsilon
                };
                _tracks[key] = track;
            }
            else
            {
                track.Target = target;
                track.Config = config;
                track.PositionEpsilon = positionEpsilon;
                track.VelocityEpsilon = velocityEpsilon;
            }

            if (reduced || IsAtEquilibrium(track.Value, track.Target, track.Velocity, track.PositionEpsilon, track.VelocityEpsilon))
            {
                track.Value = target;
                track.Velocity = 0.0;
                track.IsActive = false;
            }
            else
            {
                track.IsActive = true;
                anyActivated = true;
            }
        }

        if (anyActivated || HasActiveSprings)
        {
            EnsureSubscribedRendering();
            if (!anyActivated)
            {
                FrameUpdated?.Invoke();
            }
        }
        else
        {
            UnsubscribeRendering();
            FrameUpdated?.Invoke();
            Settled?.Invoke();
        }
    }

    /// <summary>
    /// Updates multiple spring targets atomically with independent per-channel physics configs
    /// (enables asymmetric liquid-droplet viscous expansion/collapse across Width, Height, and Ear radii).
    /// </summary>
    public void SetTargets(
        ReadOnlySpan<(string Key, double Target, SpringConfig Config)> targets,
        double positionEpsilon = DefaultPositionEpsilon,
        double velocityEpsilon = DefaultVelocityEpsilon)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        bool reduced = IsReducedMotionActive;
        bool anyActivated = false;

        foreach ((string key, double target, SpringConfig config) in targets)
        {
            if (!_tracks.TryGetValue(key, out SpringTrack? track))
            {
                track = new SpringTrack
                {
                    Value = target,
                    Target = target,
                    Velocity = 0.0,
                    Config = config,
                    PositionEpsilon = positionEpsilon,
                    VelocityEpsilon = velocityEpsilon
                };
                _tracks[key] = track;
            }
            else
            {
                track.Target = target;
                track.Config = config;
                track.PositionEpsilon = positionEpsilon;
                track.VelocityEpsilon = velocityEpsilon;
            }

            if (reduced || IsAtEquilibrium(track.Value, track.Target, track.Velocity, track.PositionEpsilon, track.VelocityEpsilon))
            {
                track.Value = target;
                track.Velocity = 0.0;
                track.IsActive = false;
            }
            else
            {
                track.IsActive = true;
                anyActivated = true;
            }
        }

        if (anyActivated || HasActiveSprings)
        {
            EnsureSubscribedRendering();
            if (!anyActivated)
            {
                FrameUpdated?.Invoke();
            }
        }
        else
        {
            UnsubscribeRendering();
            FrameUpdated?.Invoke();
            Settled?.Invoke();
        }
    }

    public double GetValue(string key, double fallback = 0.0)
    {
        return _tracks.TryGetValue(key, out SpringTrack? track) ? track.Value : fallback;
    }

    public double GetVelocity(string key)
    {
        return _tracks.TryGetValue(key, out SpringTrack? track) ? track.Velocity : 0.0;
    }

    public double GetTarget(string key, double fallback = 0.0)
    {
        return _tracks.TryGetValue(key, out SpringTrack? track) ? track.Target : fallback;
    }

    /// <summary>
    /// Advances all active springs deterministically by <paramref name="deltaTimeSeconds"/>.
    /// Returns true if any spring remains active after stepping.
    /// </summary>
    public bool Step(double deltaTimeSeconds)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (deltaTimeSeconds <= 0.0)
        {
            return HasActiveSprings;
        }

        double clampedDt = Math.Min(deltaTimeSeconds, MaxDeltaSeconds);
        bool reduced = IsReducedMotionActive;
        bool anyChanged = false;
        bool anyStillActive = false;

        foreach (SpringTrack track in _tracks.Values)
        {
            if (!track.IsActive)
            {
                continue;
            }

            anyChanged = true;

            if (reduced)
            {
                track.Value = track.Target;
                track.Velocity = 0.0;
                track.IsActive = false;
                continue;
            }

            bool settled = StepAnalytical(
                ref track.Value,
                ref track.Velocity,
                track.Target,
                track.Config,
                clampedDt,
                track.PositionEpsilon,
                track.VelocityEpsilon);

            track.IsActive = !settled;
            if (track.IsActive)
            {
                anyStillActive = true;
            }
        }

        if (anyChanged)
        {
            FrameUpdated?.Invoke();
        }

        if (!anyStillActive)
        {
            UnsubscribeRendering();
            if (anyChanged)
            {
                Settled?.Invoke();
            }
        }

        return anyStillActive;
    }

    /// <summary>
    /// Exact closed-form analytical solution for the damped harmonic oscillator
    /// m*x'' + c*x' + k*(x - target) = 0. Unconditionally stable and identical at 60/120/144/240 Hz.
    /// </summary>
    public static bool StepAnalytical(
        ref double value,
        ref double velocity,
        double target,
        SpringConfig config,
        double deltaTimeSeconds,
        double positionEpsilon = DefaultPositionEpsilon,
        double velocityEpsilon = DefaultVelocityEpsilon)
    {
        if (deltaTimeSeconds <= 0.0)
        {
            return IsAtEquilibrium(value, target, velocity, positionEpsilon, velocityEpsilon);
        }

        double mass = Math.Max(1e-6, config.Mass);
        double stiffness = Math.Max(1e-6, config.Stiffness);
        double damping = Math.Max(0.0, config.Damping);

        double omega0 = Math.Sqrt(stiffness / mass);
        double zeta = damping / (2.0 * Math.Sqrt(stiffness * mass));

        double displacement = value - target;
        double v0 = velocity;
        double newDisplacement;
        double newVelocity;

        const double criticalBand = 1e-4;

        if (zeta < 1.0 - criticalBand)
        {
            // Underdamped
            double omegaD = omega0 * Math.Sqrt(1.0 - (zeta * zeta));
            double decay = Math.Exp(-zeta * omega0 * deltaTimeSeconds);
            double cosTerm = Math.Cos(omegaD * deltaTimeSeconds);
            double sinTerm = Math.Sin(omegaD * deltaTimeSeconds);

            double a = displacement;
            double b = (v0 + (zeta * omega0 * displacement)) / omegaD;

            newDisplacement = decay * ((a * cosTerm) + (b * sinTerm));
            newVelocity = decay * (
                (((-zeta * omega0 * a) + (omegaD * b)) * cosTerm) +
                (((-zeta * omega0 * b) - (omegaD * a)) * sinTerm));
        }
        else if (zeta <= 1.0 + criticalBand)
        {
            // Critically damped
            double decay = Math.Exp(-omega0 * deltaTimeSeconds);
            double a = displacement;
            double b = v0 + (omega0 * displacement);

            newDisplacement = decay * (a + (b * deltaTimeSeconds));
            newVelocity = decay * (b - (omega0 * (a + (b * deltaTimeSeconds))));
        }
        else
        {
            // Overdamped
            double rootTerm = omega0 * Math.Sqrt((zeta * zeta) - 1.0);
            double r1 = (-zeta * omega0) + rootTerm;
            double r2 = (-zeta * omega0) - rootTerm;

            double c1 = (v0 - (r2 * displacement)) / (r1 - r2);
            double c2 = displacement - c1;

            double e1 = Math.Exp(r1 * deltaTimeSeconds);
            double e2 = Math.Exp(r2 * deltaTimeSeconds);

            newDisplacement = (c1 * e1) + (c2 * e2);
            newVelocity = (c1 * r1 * e1) + (c2 * r2 * e2);
        }

        value = target + newDisplacement;
        velocity = newVelocity;

        if (IsAtEquilibrium(value, target, velocity, positionEpsilon, velocityEpsilon))
        {
            value = target;
            velocity = 0.0;
            return true;
        }

        return false;
    }

    private static bool IsAtEquilibrium(
        double value,
        double target,
        double velocity,
        double positionEpsilon,
        double velocityEpsilon)
    {
        return Math.Abs(value - target) < positionEpsilon && Math.Abs(velocity) < velocityEpsilon;
    }

    private void EnsureSubscribedRendering()
    {
        if (_isSubscribed || _disposed)
        {
            return;
        }

        _lastTimestamp = Stopwatch.GetTimestamp();
        _energySaverAccumulator = 0.0;
        CompositionTarget.Rendering += OnCompositionTargetRendering;
        _isSubscribed = true;
    }

    private void UnsubscribeRendering()
    {
        if (!_isSubscribed)
        {
            return;
        }

        CompositionTarget.Rendering -= OnCompositionTargetRendering;
        _isSubscribed = false;
        _energySaverAccumulator = 0.0;
    }

    private void OnCompositionTargetRendering(object? sender, EventArgs e)
    {
        if (_disposed)
        {
            UnsubscribeRendering();
            return;
        }

        long now = Stopwatch.GetTimestamp();
        double dt = (now - _lastTimestamp) / (double)Stopwatch.Frequency;
        _lastTimestamp = now;

        if (dt <= 0.0)
        {
            return;
        }

        if (EnergySaverActive && !IsReducedMotionActive)
        {
            _energySaverAccumulator += dt;
            if (_energySaverAccumulator < EnergySaverMinIntervalSeconds)
            {
                return;
            }

            dt = _energySaverAccumulator;
            _energySaverAccumulator = 0.0;
        }

        Step(dt);
    }

    private static bool DefaultReducedMotionCheck()
    {
        try
        {
            return !SystemParameters.ClientAreaAnimation;
        }
        catch
        {
            return false;
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        UnsubscribeRendering();
        _tracks.Clear();
    }
}
