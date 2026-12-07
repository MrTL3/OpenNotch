// SPDX-License-Identifier: MPL-2.0
using OpenNotch.Core;
using OpenNotch.PluginSdk;
using Xunit;

namespace OpenNotch.UnitTests;

public sealed class NotchStateMachineTests
{
    [Fact]
    public void InitialState_IsIdleDocked_AndSwitchesToActiveCompactWithActivity()
    {
        var sm = new NotchStateMachine("MONITOR-1");
        Assert.Equal(NotchVisualState.IdleDocked, sm.CurrentState);

        sm.SetBackgroundActivity("media", true);
        Assert.Equal(NotchVisualState.IdleActiveCompact, sm.CurrentState);

        sm.SetBackgroundActivity("media", false);
        Assert.Equal(NotchVisualState.IdleDocked, sm.CurrentState);
    }

    [Fact]
    public void Fullscreen_OverridesAndUnpins_AndRestoresActiveCompactOnExit()
    {
        var sm = new NotchStateMachine("MONITOR-1");
        sm.SetBackgroundActivity("pomodoro", true);
        Assert.True(sm.TryTransition(new NotchStateRequest(NotchVisualState.PinnedExpanded, "UserPin")));
        Assert.Equal(NotchVisualState.PinnedExpanded, sm.CurrentState);

        // Passive collapse should be blocked while pinned
        Assert.False(sm.TryTransition(new NotchStateRequest(NotchVisualState.IdleDocked, "MouseLeave")));
        Assert.Equal(NotchVisualState.PinnedExpanded, sm.CurrentState);

        // Fullscreen forces HiddenFullscreen
        sm.SetMonitorFullscreen(true);
        Assert.Equal(NotchVisualState.HiddenFullscreen, sm.CurrentState);

        // Non-forced hover during fullscreen is rejected
        Assert.False(sm.TryTransition(new NotchStateRequest(NotchVisualState.HoverPreview, "Hover")));

        // Exiting fullscreen restores IdleActiveCompact because pomodoro is active
        sm.SetMonitorFullscreen(false);
        Assert.Equal(NotchVisualState.IdleActiveCompact, sm.CurrentState);
    }

    [Fact]
    public void HudPriorityArbitration_AndExpiration_WorkDeterministically()
    {
        var sm = new NotchStateMachine("MONITOR-1");
        var highHud = new HudPresentationRequest(HudKind.Battery, "Battery Low", Priority: 150);
        var lowHud = new HudPresentationRequest(HudKind.Volume, "Volume", Priority: 100);

        Assert.True(sm.PushTransientHud(highHud));
        Assert.Equal(NotchVisualState.HudOverlay, sm.CurrentState);
        Assert.Equal(HudKind.Battery, sm.ActiveHud?.Kind);

        // Lower priority HUD is ignored while higher priority is showing
        Assert.False(sm.PushTransientHud(lowHud));
        Assert.Equal(HudKind.Battery, sm.ActiveHud?.Kind);

        sm.ExpireTransientHud();
        Assert.Equal(NotchVisualState.IdleDocked, sm.CurrentState);
        Assert.Null(sm.ActiveHud);
    }

    [Fact]
    public void DragDropTarget_IgnoresLowPriorityHud()
    {
        var sm = new NotchStateMachine("MONITOR-1");
        Assert.True(sm.TryTransition(new NotchStateRequest(NotchVisualState.DragDropTarget, "OleDragEnter")));
        Assert.False(sm.PushTransientHud(new HudPresentationRequest(HudKind.Volume, "Vol", Priority: 100)));
        Assert.Equal(NotchVisualState.DragDropTarget, sm.CurrentState);
    }

    [Fact]
    public void StandalonePluginPage_SwitchesCleanlyAndRestoresSameBuiltInTab()
    {
        var sm = new NotchStateMachine("MONITOR-1");
        var transitions = new List<NotchStateTransitionEventArgs>();
        sm.StateChanged += (_, args) => transitions.Add(args);

        Assert.True(sm.TryTransition(new NotchStateRequest(NotchVisualState.ExpandedPanel, "Click", PreferredTab: NotchPanelTab.Media)));
        Assert.Equal(NotchPanelTab.Media, sm.ActiveTab);
        Assert.Null(sm.ActivePluginWidgetId);

        sm.SetActivePluginPage("opennotch.sample.focus-pulse.card");
        Assert.Equal("opennotch.sample.focus-pulse.card", sm.ActivePluginWidgetId);
        Assert.Equal("opennotch.sample.focus-pulse.card", transitions[^1].ActivePluginWidgetId);

        // Returning to the same built-in tab (Media) must fire a transition and clear ActivePluginWidgetId
        sm.SetActiveTab(NotchPanelTab.Media);
        Assert.Null(sm.ActivePluginWidgetId);
        Assert.Equal(NotchPanelTab.Media, sm.ActiveTab);
        Assert.Null(transitions[^1].ActivePluginWidgetId);
    }
}
