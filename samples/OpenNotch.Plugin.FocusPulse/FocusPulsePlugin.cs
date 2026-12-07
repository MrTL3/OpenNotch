// SPDX-License-Identifier: Apache-2.0
using System.ComponentModel;
using System.Globalization;
using OpenNotch.PluginSdk;

namespace OpenNotch.Plugin.FocusPulse;

/// <summary>
/// Interactive zero-permission sample plugin demonstrating Open Notch's declarative plugin SDK,
/// isolated AssemblyLoadContext loading, scoped IPluginStorage persistence, and live button actions.
/// </summary>
public sealed class FocusPulsePlugin : IOpenNotchPlugin
{
    public const string CanonicalPluginId = "opennotch.sample.focus-pulse";

    private IOpenNotchPluginContext? _context;
    private FocusPulseWidget? _widget;

    public string PluginId => CanonicalPluginId;

    public async ValueTask InitializeAsync(IOpenNotchPluginContext context, CancellationToken cancellationToken = default)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _widget = new FocusPulseWidget();
        await _widget.ActivateAsync(context, cancellationToken);
    }

    public IReadOnlyList<IDeclarativePluginWidget> CreateWidgets()
    {
        _widget ??= new FocusPulseWidget();
        return [_widget];
    }

    public async ValueTask DisposeAsync()
    {
        if (_widget is not null)
        {
            await _widget.DisposeAsync();
            _widget = null;
        }

        _context = null;
    }
}

internal sealed class FocusPulseDescriptor : IWidgetDescriptor
{
    private static readonly IReadOnlySet<WidgetRegion> Regions = new HashSet<WidgetRegion>
    {
        WidgetRegion.ExpandedPanel
    };

    private static readonly IReadOnlySet<string> EmptyPermissions = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    public string WidgetId => "opennotch.sample.focus-pulse.card";
    public string DisplayName => "Focus Pulse";
    public string Description => "Ventana independiente de prueba para verificar carga de plugins, almacenamiento aislado y acciones declarativas.";
    public Version ContractVersion => new(1, 0, 0);
    public IReadOnlySet<WidgetRegion> SupportedRegions => Regions;
    public NotchPanelTab PreferredTab => NotchPanelTab.Today;
    public int DefaultPriority => 10;
    public IReadOnlySet<string> RequiredPermissions => EmptyPermissions;
    public bool IsBuiltIn => false;
    public string TabIconGlyph => "\uE945";
    public bool EmbedInPreferredTab => false;
}

internal sealed class FocusPulseStubViewModel : IWidgetViewModel
{
    public FocusPulseStubViewModel(string widgetId, WidgetRegion region)
    {
        WidgetId = widgetId;
        ActiveRegion = region;
    }

    public string WidgetId { get; }
    public WidgetRegion ActiveRegion { get; }
    public bool IsActive => true;

    public event PropertyChangedEventHandler? PropertyChanged
    {
        add { }
        remove { }
    }
}

internal sealed class FocusPulseWidget : IDeclarativePluginWidget
{
    private const string StorageFile = "pulse_count.txt";
    private const int DailyGoal = 10;

    private readonly List<double> _history = [1, 2, 1, 3, 2, 4];
    private IOpenNotchPluginContext? _context;
    private int _pulseCount;

    public IWidgetDescriptor Descriptor { get; } = new FocusPulseDescriptor();

    public event EventHandler? PresentationInvalidated;

    public IWidgetViewModel CreateViewModel(WidgetRegion region) =>
        new FocusPulseStubViewModel(Descriptor.WidgetId, region);

    public async ValueTask ActivateAsync(IOpenNotchPluginContext context, CancellationToken cancellationToken = default)
    {
        _context = context;
        try
        {
            string? saved = await context.Storage.ReadTextAsync(StorageFile, cancellationToken);
            if (!string.IsNullOrWhiteSpace(saved) &&
                int.TryParse(saved.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed) &&
                parsed >= 0)
            {
                _pulseCount = parsed;
            }
        }
        catch
        {
            _pulseCount = 0;
        }
    }

    public ValueTask DeactivateAsync(CancellationToken cancellationToken = default)
    {
        _context = null;
        return ValueTask.CompletedTask;
    }

    public WidgetPresentationModel BuildPresentation(WidgetRegion region)
    {
        double clamped = Math.Clamp(_pulseCount, 0, DailyGoal);
        string statusText = _pulseCount >= DailyGoal
            ? "¡Meta de prueba alcanzada! Plugin 100% operativo ✓"
            : $"Plugin cargado en ALC aislado · Pulsos guardados: {_pulseCount}/{DailyGoal}";

        List<PluginCardNode> nodes =
        [
            new PluginCardNode(
                Kind: PluginNodeKind.Container,
                Layout: PluginNodeLayout.Horizontal,
                Children:
                [
                    new PluginCardNode(Kind: PluginNodeKind.Badge, Text: "Plugin OK", AccentHex: "#38BDF8"),
                    new PluginCardNode(Kind: PluginNodeKind.TabularMetric, Text: $"{_pulseCount} / {DailyGoal}", SecondaryText: "pulsos", AccentHex: "#A78BFA")
                ]),
            new PluginCardNode(Kind: PluginNodeKind.Text, Text: statusText),
            new PluginCardNode(Kind: PluginNodeKind.ProgressBar, ProgressValue: clamped, ProgressMax: DailyGoal, AccentHex: "#38BDF8"),
            new PluginCardNode(Kind: PluginNodeKind.Sparkline, SparklinePoints: _history.ToArray(), AccentHex: "#A78BFA"),
            new PluginCardNode(
                Kind: PluginNodeKind.Container,
                Layout: PluginNodeLayout.Horizontal,
                Children:
                [
                    new PluginCardNode(Kind: PluginNodeKind.Button, Text: "+1 Pulso", ActionId: "pulse.add", AccentHex: "#38BDF8"),
                    new PluginCardNode(Kind: PluginNodeKind.Button, Text: "Reiniciar", ActionId: "pulse.reset")
                ])
        ];

        return new WidgetPresentationModel(
            WidgetId: Descriptor.WidgetId,
            Region: region,
            Title: "Focus Pulse · Plugin de Prueba",
            IsActive: true,
            Nodes: nodes,
            StatusAccentHex: "#38BDF8",
            UpdatedAtUtc: DateTimeOffset.UtcNow);
    }

    public async ValueTask InvokeActionAsync(
        string actionId,
        IReadOnlyDictionary<string, string>? args,
        CancellationToken cancellationToken = default)
    {
        switch (actionId)
        {
            case "pulse.add":
                _pulseCount++;
                _history.Add(Math.Min(10, (_pulseCount % 8) + 2));
                if (_history.Count > 16)
                {
                    _history.RemoveAt(0);
                }
                break;

            case "pulse.reset":
                _pulseCount = 0;
                _history.Clear();
                _history.AddRange([1, 2, 1, 2]);
                break;

            default:
                return;
        }

        if (_context is not null)
        {
            await _context.Storage.WriteTextAsync(
                StorageFile,
                _pulseCount.ToString(CultureInfo.InvariantCulture),
                cancellationToken);
        }

        PresentationInvalidated?.Invoke(this, EventArgs.Empty);
    }

    public ValueTask DisposeAsync()
    {
        _context = null;
        return ValueTask.CompletedTask;
    }
}
