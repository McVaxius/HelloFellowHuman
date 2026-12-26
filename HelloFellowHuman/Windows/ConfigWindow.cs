using Dalamud.Bindings.ImGui;
using AethertekUI;
using AethertekUI.Dalamud;
using HelloFellowHuman.Ui;
using Dalamud.Interface;
using Dalamud.Interface.Windowing;
using HelloFellowHuman.Models;
using HelloFellowHuman.Services;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Text;

namespace HelloFellowHuman.Windows;

public class ConfigWindow : Window, IDisposable
{
    private readonly AethertekUI.Dalamud.MaterialSupportLog supportLog = new();
    private readonly MaterialWindowMotion windowMotion = new();
    private readonly MaterialWindowLock movementLock = new();
    private readonly Configuration config;
    private readonly Plugin plugin;
    
    private string newPresetName = string.Empty;
    private readonly Dictionary<int, string> emoteSearchFilters = new();
    private bool hasLoggedWindowLoad = false;
    private bool configurationTabRequested;
    
    // Color picker state management
    private readonly Dictionary<string, Vector3> editingColors = new();
    
    public ConfigWindow(Plugin plugin) : base($"Hello Fellow Human Config v{Assembly.GetExecutingAssembly().GetName().Version}###HFHConfig")
    {
        this.plugin = plugin;
        this.config = plugin.Configuration;
        
        Size = new Vector2(920, 620);
        SizeCondition = ImGuiCond.FirstUseEver;
        
        TitleBarButtons.Add(new()
        {
            Icon = FontAwesomeIcon.Cog, Priority = 0, IconOffset = new(2, 1),
            Click = button =>
            {
                if (button != ImGuiMouseButton.Left) return;
                configurationTabRequested = true;
                ImGui.SetWindowCollapsed(WindowName, false);
            },
            ShowTooltip = () => UiGui.SetTooltip("Configuration"),
        });
        TitleBarButtons.Add(new()
        {
            Icon = FontAwesomeIcon.Wrench, Priority = -10, IconOffset = new(2, 1),
            Click = button => { if (button == ImGuiMouseButton.Left) plugin.OpenSetupWizard(SetupWizardMode.Setup); },
            ShowTooltip = () => UiGui.SetTooltip("Create a reaction with a plain-language guided wizard"),
        });
        TitleBarButtons.Add(new()
        {
            Icon = FontAwesomeIcon.PowerOff, Priority = -20, IconOffset = new(2, 1),
            Click = button =>
            {
                if (button == ImGuiMouseButton.Left && plugin.ConfigManager.GetCurrentAccount() is { } account)
                    SetAccountEnabled(account, !account.Enabled);
            },
            ShowTooltip = () => MaterialText.SetTooltip(plugin.ConfigManager.GetCurrentAccount() is { } account
                ? UiText.T("Enabled") + ": " + UiText.T(account.Enabled ? "Yes" : "No")
                : UiText.T("Log in and select an account before editing presets.")),
        });
    }
    
    public override void PreDraw()
    {
        windowMotion.Prepare(this, reducedMotion: !plugin.Configuration.UiStylingEnabled, roundedCorners: plugin.Configuration.UiStylingEnabled);
        movementLock.Apply(this, plugin.Configuration.UiWindowsLocked);
    }

    public override void PostDraw()
    {
        movementLock.Restore(this);
        windowMotion.Restore(this);
        var version = Assembly.GetExecutingAssembly().GetName().Version;
        UiGui.ImageTitleWithStatus(this, "Hello Fellow Human — " + UiText.T("Configuration") + $" v{version}", plugin.OriginalIcon, status: plugin.TitlebarStatus);
    }

    public override void Draw()
    {
        plugin.Appearance.PrepareBackgroundOpacity(this, ImGui.IsWindowAppearing());
        MaterialSkin.Backdrop();
        using var structuralBackgrounds = MaterialSkin.StructuralBackgroundStyle();
        windowMotion.DrawChrome();
        // Log window load once
        if (!hasLoggedWindowLoad)
        {
            Plugin.Log.Debug("[HFH] Config window opened - NEW DLL v2.0");
            hasLoggedWindowLoad = true;
        }
        
        // UNIQUE MARKER: This should appear in logs if new DLL is loaded
        // Plugin.Log.Debug("[HFH] NEW DLL LOADED - If you see this, the fix is working");
        
        DrawHeader();
        statusRowOrigin = ImGui.GetCursorScreenPos();
        var scale = MaterialTheme.Metrics.Scale;
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(48, HfhPresentation.Compact ? 10 : 14) * scale);
        bool tabsOpen;
        using (MaterialText.PushLineHeight(UiText.T("Presets"), UiText.T("Configuration"), UiText.T("Window appearance")))
            tabsOpen = ImGui.BeginTabBar("HFHTabBar", ImGuiTabBarFlags.FittingPolicyScroll);
        ImGui.PopStyleVar();
        if (tabsOpen)
        {
            bool presetsOpen = true;
            if (UiGui.BeginTabItem("Presets", ref presetsOpen, ImGuiTabItemFlags.None))
            {
                DrawPresetsTab();
                ImGui.EndTabItem();
            }
            
            bool configOpen = true;
            var configurationFlags = configurationTabRequested ? ImGuiTabItemFlags.SetSelected : ImGuiTabItemFlags.None;
            configurationTabRequested = false;
            if (UiGui.BeginTabItem("Configuration", ref configOpen, configurationFlags))
            {
                DrawConfigurationTab();
                ImGui.EndTabItem();
            }
            
            using (var appearance = MaterialTabs.Item(UiText.T("Window appearance") + "###WindowAppearance", ImGuiTabItemFlags.NoPushId))
            {
                if (appearance.Visible)
                {
                    ImGui.PushID("Configuration");
                    try
                    {
                        ImGui.PushID("settings-appearance");
                        try { plugin.Appearance.DrawSelector(); } finally { ImGui.PopID(); }
                        var density = config.UiCompact;
                        if (UiGui.Checkbox("Compact mode", ref density)) { config.UiCompact = density; plugin.SaveConfig(); }
                        plugin.Appearance.DrawWindowSettings();
                    }
                    finally { ImGui.PopID(); }
                }
            }
            ImGui.EndTabBar();
        }
    }
    
    private Vector2 statusRowOrigin;

    private void DrawHeader()
    {
        if (MaterialTheme.Current.IsLcars)
        {
            MaterialLcars.Header("Hello Fellow Human");
            if (UiGui.Button("\u2661 Ko-fi \u2661", UiText.T("Support on Ko-fi"), MaterialIcon.Heart))
                Process.Start(new ProcessStartInfo { FileName = "https://ko-fi.com/mcvaxius", UseShellExecute = true });
            if (ImGui.IsItemHovered()) UiGui.SetTooltip("Support development on Ko-fi");
            UiGui.SameLineIfFits(UiGui.ButtonWidth("Guided Setup", MaterialIcon.Document));
            if (UiGui.Button("Guided Setup", icon: MaterialIcon.Document)) plugin.OpenSetupWizard(SetupWizardMode.Setup);
            if (ImGui.IsItemHovered()) UiGui.SetTooltip("Create a reaction with a plain-language guided wizard");
            ImGui.Spacing();
            return;
        }
        var scale = MaterialTheme.Metrics.Scale;
        var compact = HfhPresentation.Compact;
        var start = ImGui.GetCursorScreenPos(); var width = ImGui.GetContentRegionAvail().X;
        var icon = plugin.OriginalIcon;
        MaterialCanvas.DrawImage(ImGui.GetWindowDrawList(), icon.Handle, icon.Size,
            start, start + new Vector2((compact ? 44 : 52) * scale));
        ImGui.SetCursorScreenPos(start + new Vector2(compact ? 62 : 76, 0) * scale);
        using (UiText.Font(compact ? UiFontRole.CompactTitle : UiFontRole.Title)) MaterialText.Text("Hello Fellow Human");
        var titleMax = ImGui.GetItemRectMax();
        ImGui.SetCursorScreenPos(start + new Vector2(compact ? 62 : 76, compact ? 34 : 39) * scale);
        UiGui.TextColored(MaterialTheme.Current.Colors.OnSurfaceVariant, "A friendlier Eorzea, one emote at a time.");
        var subtitleMax = ImGui.GetItemRectMax();
        var supportWidth = UiGui.ButtonWidth("Support on Ko-fi", MaterialIcon.Heart);
        var setupWidth = UiGui.ButtonWidth("Guided Setup", MaterialIcon.Document);
        var toolsWidth = supportWidth + setupWidth + ImGui.GetStyle().ItemSpacing.X;
        var brandWidth = Math.Max(titleMax.X, subtitleMax.X) - start.X;
        var right = width >= toolsWidth + brandWidth + ImGui.GetStyle().ItemSpacing.X;
        ImGui.SetCursorScreenPos(right ? start + new Vector2(width - toolsWidth, 5 * scale)
            : new Vector2(start.X, Math.Max(start.Y + (compact ? 61 : 72) * scale, subtitleMax.Y + ImGui.GetStyle().ItemSpacing.Y)));
        ImGui.BeginGroup();
        if (UiGui.Button("\u2661 Ko-fi \u2661", UiText.T("Support on Ko-fi"), MaterialIcon.Heart))
            Process.Start(new ProcessStartInfo { FileName = "https://ko-fi.com/mcvaxius", UseShellExecute = true });
        if (ImGui.IsItemHovered()) UiGui.SetTooltip("Support development on Ko-fi");
        UiGui.SameLineIfFits(setupWidth);
        if (UiGui.Button("Guided Setup", icon: MaterialIcon.Document)) plugin.OpenSetupWizard(SetupWizardMode.Setup);
        if (ImGui.IsItemHovered()) UiGui.SetTooltip("Create a reaction with a plain-language guided wizard");
        ImGui.EndGroup();
        var bottom = Math.Max(start.Y + (right ? HfhPresentation.HeaderHeight : compact ? 105 : 122) * scale, ImGui.GetItemRectMax().Y + HfhPresentation.Gap * scale);
        ImGui.SetCursorScreenPos(new Vector2(start.X, bottom));
        ImGui.Separator();
    }

    private bool DrawStatusControls()
    {
        var account = plugin.ConfigManager.GetCurrentAccount();
        if (account == null) { UiGui.TextWrapped("Log in and select an account before editing presets."); return false; }
        var body = ImGui.GetCursorScreenPos();
        var total = UiGui.CheckboxWidth("Enabled") + UiGui.CheckboxWidth("DTR ON") + UiGui.CheckboxWidth("Krangle") + 3 * ImGui.GetStyle().ItemSpacing.X;
        var rightEdge = ImGui.GetWindowPos().X + ImGui.GetWindowContentRegionMax().X;
        var onTabs = rightEdge - total > statusRowOrigin.X + 450 * MaterialTheme.Metrics.Scale;
        if (onTabs) ImGui.SetCursorScreenPos(new Vector2(rightEdge - total, statusRowOrigin.Y));
        var enabled = account.Enabled;
        if (UiGui.Checkbox("Enabled", ref enabled))
            SetAccountEnabled(account, enabled);
        if (ImGui.IsItemHovered()) UiGui.SetTooltip("Enable/disable the plugin's emote automation");
        UiGui.SameLineIfFits(UiGui.CheckboxWidth("DTR ON"));
        var dtr = config.DtrBarEnabled;
        if (UiGui.Checkbox("DTR ON", ref dtr)) { config.DtrBarEnabled = dtr; plugin.SaveConfig(); }
        if (ImGui.IsItemHovered()) UiGui.SetTooltip("Show/hide the DTR bar entry (server info bar)");
        UiGui.SameLineIfFits(UiGui.CheckboxWidth("Krangle"));
        var krangle = config.KrangleEnabled;
        if (UiGui.Checkbox("Krangle", ref krangle)) { config.KrangleEnabled = krangle; plugin.SaveConfig(); KrangleService.ClearCache(); }
        if (ImGui.IsItemHovered()) UiGui.SetTooltip("Obfuscate player names with military/exercise words.\nUseful for screenshots.");
        if (onTabs) ImGui.SetCursorScreenPos(body);
        else ImGui.Spacing();
        return true;
    }

    private void SetAccountEnabled(AccountConfig account, bool enabled)
    {
        account.Enabled = enabled;
        plugin.ConfigManager.SaveCurrentAccount();
        Plugin.Log.Info($"Hello Fellow Human {(enabled ? "enabled" : "disabled")}");
    }

    private void DrawConfigurationTab()
    {
        supportLog.Draw(Plugin.PluginInterface, key => UiText.T(key),
            path => System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo { FileName = path, UseShellExecute = true }), ex => Plugin.Log.Error(ex, "Dalamud log export failed."), Plugin.CommandManager);
        if (!DrawStatusControls()) return;
        var dtrMode = config.DtrBarMode;
        var dtrModes = new[] { "Text Only", "Icon+Text", "Icon Only" };
        ImGui.SetNextItemWidth(120);
        if (UiGui.Combo("DTR Mode", ref dtrMode, dtrModes, dtrModes.Length))
        {
            config.DtrBarMode = dtrMode;
            plugin.SaveConfig();
        }
        if (ImGui.IsItemHovered())
            UiGui.SetTooltip("DTR bar display mode:\nText Only: 'HFH: ON/OFF [preset]'\nIcon+Text: '● HFH'\nIcon Only: '●'");
        
        ImGui.Spacing();
        UiGui.Text("DTR Icons (max 3 characters)");
        ImGui.SameLine();
        HelpMarker("Customize the glyphs shown in icon modes when HFH is enabled/disabled.");
        ImGui.SameLine();
        if (UiGui.SmallButton("Copy Icon Guide Link##hfh"))
        {
            ImGui.SetClipboardText(IconGuideUrl);
            Plugin.Log.Info("Copied icon guide link to clipboard");
        }
        if (ImGui.IsItemHovered())
            UiGui.SetTooltip("Copies the Lodestone blog link with suggested glyphs");

        var enabledIcon = config.DtrIconEnabled;
        if (DrawIconInputs("Enabled", ref enabledIcon, "\uE03C"))
        {
            config.DtrIconEnabled = enabledIcon;
            plugin.SaveConfig();
        }

        var disabledIcon = config.DtrIconDisabled;
        if (DrawIconInputs("Disabled", ref disabledIcon, "\uE03D"))
        {
            config.DtrIconDisabled = disabledIcon;
            plugin.SaveConfig();
        }

    }

    private static readonly string[] RuleColumns =
        ["Type", "ALL", "ToT", "Name", "Command", "Wait", "Repeat", "Dist/Emote", "Weather", "Emote Range", "Glow", "Color", "Remove"];
    private EmoteLine? focusedRule;
    private bool scrollToFocusedRule;
    private EmotePreset? editedPreset;

    private void DrawPresetsTab()
    {
        if (!DrawStatusControls()) return;
        var account = plugin.ConfigManager.GetOrCreateCurrentAccount();
        account.Initialize();
        var index = Math.Clamp(account.SelectedPresetIndex, 0, account.Presets.Count - 1);
        DrawPresetToolbar(account, ref index);
        var preset = account.Presets[index];
        if (!ReferenceEquals(editedPreset, preset))
        {
            editedPreset = preset;
            focusedRule = null;
            ClearRuleEditorState();
        }

        DrawRuleLayout();
        if (config.UiFocusedRuleEditor)
            DrawFocusedRules(preset);
        else
            DrawRuleTable(preset);
        DrawAddRuleActions(preset, index);
    }

    private string PresetDisplayName(EmotePreset preset)
    {
        var name = preset.Name == "DEFAULT PRESET" ? UiText.T(preset.Name)
            : config.KrangleEnabled ? KrangleService.KrangleName(preset.Name) : preset.Name;
        return name;
    }

    private void SelectPreset(AccountConfig account, int index)
    {
        if (account.SelectedPresetIndex == index) return;
        account.SelectedPresetIndex = index;
        foreach (var line in account.Presets[index].Lines)
            line.ResetRuntimeState();
        plugin.ConfigManager.SaveCurrentAccount();
    }

    private void DrawPresetToolbar(AccountConfig account, ref int index)
    {
        var gap = ImGui.GetStyle().ItemSpacing.X;
        var scale = MaterialTheme.Metrics.Scale;
        var width = ImGui.GetContentRegionAvail().X;
        var nameWidth = MaterialText.Measure(UiText.T("Preset")).X;
        var newWidth = Math.Max(UiGui.ButtonWidth("+ New Preset"), UiGui.ButtonWidth("New"));
        var exportWidth = UiGui.ButtonWidth("Export");
        var importWidth = UiGui.ButtonWidth("Import");
        var manageWidth = UiGui.ButtonWidth("Manage");
        var actionsWidth = newWidth + exportWidth + importWidth + manageWidth + 4 * gap;
        var inline = width >= nameWidth + gap + 145 * scale + actionsWidth;
        var origin = ImGui.GetCursorScreenPos();

        ImGui.AlignTextToFramePadding();
        UiGui.Text("Preset");
        ImGui.SameLine();
        ImGui.SetNextItemWidth(Math.Max(80 * scale, Math.Min(276 * scale,
            ImGui.GetContentRegionAvail().X - (inline ? actionsWidth : 0))));
        var preset = account.Presets[index];
        var preview = PresetDisplayName(preset) + " · " + UiText.T("ACTIVE");
        if (UiGui.BeginCombo("##activePreset", preview, translatePreview: false))
        {
            try
            {
                for (var i = 0; i < account.Presets.Count; i++)
                {
                    ImGui.PushID(i);
                    var selected = i == index;
                    if (UiGui.Selectable("##preset", selected, PresetDisplayName(account.Presets[i])))
                    {
                        index = i;
                        SelectPreset(account, i);
                    }
                    if (selected) ImGui.SetItemDefaultFocus();
                    ImGui.PopID();
                }
            }
            finally { ImGui.EndCombo(); }
        }

        if (inline) ImGui.SameLine();
        if (UiGui.Button("New", UiText.T("+ New Preset"))) ImGui.OpenPopup("NewPresetPopup");
        DrawNewPresetPopup(account, ref index);

        if (inline)
            ImGui.SameLine(origin.X - ImGui.GetWindowPos().X + width - exportWidth - importWidth - manageWidth - 2 * gap);
        else
            UiGui.SameLineIfFits(exportWidth);
        preset = account.Presets[index];
        if (UiGui.Button("Export")) ImGui.SetClipboardText(preset.ToBase64());
        UiGui.SameLineIfFits(importWidth);
        if (UiGui.Button("Import"))
        {
            var imported = EmotePreset.FromBase64(ImGui.GetClipboardText());
            if (imported?.Lines != null && imported.Lines.All(line => line != null))
            {
                preset.Lines = imported.Lines;
                ClearRuleEditorState();
                plugin.ConfigManager.SaveCurrentAccount();
            }
            else Plugin.Log.Error("Failed to import preset - invalid clipboard data");
        }
        UiGui.SameLineIfFits(manageWidth);
        if (UiGui.Button("Manage")) ImGui.OpenPopup("##managePreset");
        using var backdrop = MaterialSkin.BackdropStyle(popup: true);
        if (!ImGui.BeginPopup("##managePreset")) return;
        try
        {
            MaterialSkin.Backdrop();
            if (preset.Name == "DEFAULT PRESET")
            {
                if (UiGui.Button("Reset Default"))
                {
                    preset.Lines =
                    [
                        new() { TargetName = "Example Player", SlashCommand = "/wave",
                            WaitTimeAfter = 3, RepeatInterval = 5, DistanceThreshold = 5 },
                    ];
                    ClearRuleEditorState();
                    plugin.ConfigManager.SaveCurrentAccount();
                    ImGui.CloseCurrentPopup();
                }
                return;
            }

            var canDelete = index > 0 && ImGui.GetIO().KeyCtrl;
            ImGui.BeginDisabled(!canDelete);
            try
            {
                if (UiGui.Button("Delete", icon: MaterialIcon.Delete) && canDelete)
                {
                    account.Presets.RemoveAt(index);
                    index = Math.Min(index, account.Presets.Count - 1);
                    account.SelectedPresetIndex = index;
                    plugin.ConfigManager.SaveCurrentAccount();
                    ImGui.CloseCurrentPopup();
                }
            }
            finally { ImGui.EndDisabled(); }
            UiGui.Text("Hold CTRL to delete");
        }
        finally { ImGui.EndPopup(); }
    }

    private void DrawNewPresetPopup(AccountConfig account, ref int index)
    {
        ImGui.SetNextWindowSize(new Vector2(360 * MaterialTheme.Metrics.Scale, 0));
        using var backdrop = MaterialSkin.BackdropStyle(popup: true);
        if (!ImGui.BeginPopup("NewPresetPopup")) return;
        try
        {
            MaterialSkin.Backdrop();
            UiGui.Text("Enter preset name:");
            ImGui.SetNextItemWidth(-1);
            UiGui.InputText("##newpreset", ref newPresetName, 100);
            if (UiGui.Button("Create") && !string.IsNullOrWhiteSpace(newPresetName))
            {
                var preset = account.Presets[0].Clone();
                preset.Name = newPresetName;
                account.Presets.Add(preset);
                index = account.Presets.Count - 1;
                SelectPreset(account, index);
                newPresetName = string.Empty;
                ImGui.CloseCurrentPopup();
            }
            ImGui.SameLine();
            if (UiGui.Button("Cancel"))
            {
                newPresetName = string.Empty;
                ImGui.CloseCurrentPopup();
            }
        }
        finally { ImGui.EndPopup(); }
    }

    private void DrawRuleLayout()
    {
        var origin = ImGui.GetCursorScreenPos();
        var available = ImGui.GetContentRegionAvail().X;
        var row = UiText.T("Row-by-row");
        var focus = UiText.T("Focused editor");
        var gap = ImGui.GetStyle().ItemSpacing.X;
        var scale = MaterialTheme.Metrics.Scale;
        var desired = 2 * Math.Max(92 * scale,
            Math.Max(MaterialText.Measure(row).X, MaterialText.Measure(focus).X) + 16 * scale);
        var layoutWidth = MaterialText.Measure(UiText.T("Layout")).X + gap;
        ImGui.AlignTextToFramePadding();
        using (UiText.Font(HfhPresentation.Compact ? UiFontRole.CompactPaneHeading : UiFontRole.PaneHeading))
            UiGui.Text("Rules");
        var rulesWidth = ImGui.GetItemRectSize().X;
        var sameRow = available >= rulesWidth + gap + layoutWidth + desired;
        if (sameRow)
            ImGui.SameLine(origin.X - ImGui.GetWindowPos().X + available - layoutWidth - desired);
        if (available >= desired + layoutWidth)
        {
            ImGui.AlignTextToFramePadding();
            UiGui.Text("Layout");
            ImGui.SameLine();
        }
        var mode = config.UiFocusedRuleEditor;
        MaterialSegment<bool>[] layouts = [new(false, row), new(true, focus)];
        if (MaterialSegmented.Draw("ruleLayout", layouts, ref mode,
            Math.Min(desired, ImGui.GetContentRegionAvail().X), false, false, 5))
        {
            config.UiFocusedRuleEditor = mode;
            plugin.SaveConfig();
        }
    }

    private void DrawRuleTable(EmotePreset preset)
    {
        using var controls = MaterialControls.Push(MaterialControlContext.Dense);
        var scale = MaterialTheme.Metrics.Scale;
        var style = ImGui.GetStyle();
        var widths = RuleColumnWidths();
        var rowHeight = Math.Max(ImGui.GetFrameHeight(), 20 * scale) + 2 * style.CellPadding.Y + 2 * scale;
        var minimumHeight = 2 * rowHeight + style.ScrollbarSize;
        var contentHeight = (preset.Lines.Count + 1) * rowHeight + style.ScrollbarSize + 2 * scale;
        var height = Math.Min(Math.Max(minimumHeight, contentHeight),
            Math.Max(minimumHeight, ImGui.GetContentRegionAvail().Y - (HfhPresentation.Compact ? 64 : 84) * scale));
        const ImGuiTableFlags flags = ImGuiTableFlags.ScrollX | ImGuiTableFlags.ScrollY | ImGuiTableFlags.SizingFixedFit
            | ImGuiTableFlags.BordersInnerV | ImGuiTableFlags.BordersOuter | ImGuiTableFlags.RowBg
            | ImGuiTableFlags.NoSavedSettings | ImGuiTableFlags.Resizable;
        if (!ImGui.BeginTable("EmoteColumns", RuleColumns.Length, flags, new Vector2(0, height))) return;
        try
        {
            for (var col = 0; col < RuleColumns.Length; col++)
                ImGui.TableSetupColumn(RuleColumns[col], ImGuiTableColumnFlags.WidthFixed, widths[col]);
            ImGui.TableSetupScrollFreeze(1, 1);
            ImGui.TableNextRow(ImGuiTableRowFlags.Headers);
            for (var col = 0; col < RuleColumns.Length; col++)
                if (ImGui.TableSetColumnIndex(col)) UiGui.Text(RuleColumns[col]);

            for (var i = 0; i < preset.Lines.Count; i++)
            {
                var line = preset.Lines[i];
                using var validation = new MaterialStyleScope();
                if (!line.IsValid()) validation.Color(ImGuiCol.Text, new Vector4(1, 0, 0, 1));
                ImGui.TableNextRow(ImGuiTableRowFlags.None, rowHeight);
                if (ImGui.TableSetColumnIndex(0)) DrawRuleType(line, i);
                if (ImGui.TableSetColumnIndex(1)) DrawRuleAll(line, i);
                if (ImGui.TableSetColumnIndex(2)) DrawRuleTargetFirst(line, i);
                if (ImGui.TableSetColumnIndex(3)) DrawRuleName(line, i);
                if (ImGui.TableSetColumnIndex(4)) DrawRuleCommand(line, i);
                if (ImGui.TableSetColumnIndex(5)) DrawRuleWait(line, i);
                if (ImGui.TableSetColumnIndex(6)) DrawRuleRepeat(line, i);
                if (ImGui.TableSetColumnIndex(7)) DrawRuleTrigger(line, i);
                if (ImGui.TableSetColumnIndex(8)) DrawRuleWeather(line, i);
                if (ImGui.TableSetColumnIndex(9)) DrawRuleEmoteRange(line, i);
                if (ImGui.TableSetColumnIndex(10)) DrawRuleGlow(line, i);
                if (ImGui.TableSetColumnIndex(11)) DrawRuleColor(line, i);
                if (ImGui.TableSetColumnIndex(12) && preset.Lines.Count > 1 && UiGui.Button($"-##del{i}"))
                {
                    RemoveRule(preset, i);
                    break;
                }
            }
        }
        finally { ImGui.EndTable(); }
    }

    private void DrawFocusedRules(EmotePreset preset)
    {
        if (focusedRule == null || !preset.Lines.Contains(focusedRule))
            focusedRule = preset.Lines.FirstOrDefault();
        if (focusedRule == null) return;
        var scale = MaterialTheme.Metrics.Scale;
        var style = ImGui.GetStyle();
        var width = ImGui.GetContentRegionAvail().X;
        var wide = width >= 715 * scale;
        var listWidth = wide ? Math.Clamp(width * .29f, 205 * scale, 258 * scale) : width;
        var rowHeight = Math.Max(34 * scale, (wide ? 2 : 1) * ImGui.GetTextLineHeight() + 4 * scale);
        var listHeight = Math.Min(preset.Lines.Count, wide ? 6 : 3) * (rowHeight + style.ItemSpacing.Y)
            + 2 * style.WindowPadding.Y;
        if (!ImGui.BeginTable("##focusedPanes", wide ? 2 : 1,
            ImGuiTableFlags.SizingStretchSame | ImGuiTableFlags.NoSavedSettings)) return;
        try
        {
            if (wide)
            {
                ImGui.TableSetupColumn("##ruleList", ImGuiTableColumnFlags.WidthFixed, listWidth);
                ImGui.TableSetupColumn("##ruleEditor", ImGuiTableColumnFlags.WidthStretch, 1);
            }
            ImGui.TableNextRow();
            ImGui.TableSetColumnIndex(0);
            DrawFocusedRuleList(preset, listHeight, rowHeight, wide);
            if (!wide) ImGui.TableNextRow();
            ImGui.TableSetColumnIndex(wide ? 1 : 0);
            var index = preset.Lines.IndexOf(focusedRule);
            if (index >= 0) DrawFocusedRule(preset, focusedRule, index);
        }
        finally { ImGui.EndTable(); }
    }

    private void DrawFocusedRuleList(EmotePreset preset, float height, float rowHeight, bool wide)
    {
        if (ImGui.BeginChild("##focusedRuleList", new Vector2(0, height), true))
        {
            for (var i = 0; i < preset.Lines.Count; i++)
            {
                var line = preset.Lines[i];
                var summary = UiText.T(TriggerLabel(line.TriggerType));
                var command = (line.SlashCommand ?? "").Replace('\n', ' ').Replace('\r', ' ');
                var caption = wide ? summary + "\n" + command : summary + "   " + command;
                ImGui.PushID(i);
                if (UiGui.Selectable("##rule", ReferenceEquals(focusedRule, line), caption, rowHeight))
                    focusedRule = line;
                if (scrollToFocusedRule && ReferenceEquals(focusedRule, line))
                {
                    ImGui.SetScrollHereY(.5f);
                    scrollToFocusedRule = false;
                }
                ImGui.PopID();
            }
        }
        ImGui.EndChild();
    }

    private void DrawFocusedRule(EmotePreset preset, EmoteLine line, int index)
    {
        using var controls = MaterialControls.Push(MaterialControlContext.Dense);
        using var validation = new MaterialStyleScope();
        if (!line.IsValid()) validation.Color(ImGuiCol.Text, new Vector4(1, 0, 0, 1));
        MaterialText.Text(UiText.T("Edit rule") + " · " + UiText.T(TriggerLabel(line.TriggerType)));
        var scale = MaterialTheme.Metrics.Scale;
        var gap = ImGui.GetStyle().ItemSpacing.X;
        var width = ImGui.GetContentRegionAvail().X;
        var typeWidth = Math.Min(width, Math.Max(150 * scale, width * .39f));
        var inline = width >= typeWidth + gap + 140 * scale;

        ImGui.BeginGroup();
        UiGui.Text("Type");
        DrawRuleType(line, index, inline ? typeWidth : width);
        ImGui.EndGroup();
        if (inline) ImGui.SameLine();
        ImGui.BeginGroup();
        UiGui.Text("Response command");
        DrawRuleCommand(line, index);
        ImGui.EndGroup();

        ImGui.Separator();
        UiGui.Text("Audience");
        UiGui.SameLineIfFits(UiGui.CheckboxWidth("All nearby players"));
        DrawRuleAll(line, index, "All nearby players");
        UiGui.SameLineIfFits(UiGui.CheckboxWidth("Target first"));
        DrawRuleTargetFirst(line, index, "Target first");
        if (line.TargetName != "*")
        {
            UiGui.Text("Name");
            DrawRuleName(line, index);
        }

        var fieldCount = line.TriggerType == 1 ? 4 : line.TriggerType == 2 ? 2 : 3;
        var fieldWidth = (width - (fieldCount - 1) * gap) / fieldCount;
        var columns = fieldWidth >= 110 * scale;
        var field = columns ? fieldWidth : width;
        if (line.TriggerType != 2)
        {
            ImGui.BeginGroup();
            UiGui.Text(line.TriggerType == 1 ? "Emote" : "Distance");
            DrawRuleTrigger(line, index, field);
            ImGui.EndGroup();
            if (columns) ImGui.SameLine();
        }
        ImGui.BeginGroup();
        UiGui.Text("Wait");
        DrawRuleWait(line, index, field);
        ImGui.EndGroup();
        if (columns) ImGui.SameLine();
        ImGui.BeginGroup();
        UiGui.Text("Repeat");
        DrawRuleRepeat(line, index, field);
        ImGui.EndGroup();
        if (line.TriggerType == 1)
        {
            if (columns) ImGui.SameLine();
            ImGui.BeginGroup();
            UiGui.Text("Emote Range");
            DrawRuleEmoteRange(line, index, field);
            ImGui.EndGroup();
        }

        ImGui.BeginGroup();
        UiGui.Text("Weather");
        DrawRuleWeather(line, index, typeWidth);
        ImGui.EndGroup();
        UiGui.SameLineIfFits(UiGui.CheckboxWidth("Nameplate glow"));
        DrawRuleGlow(line, index, "Nameplate glow");
        UiGui.SameLineIfFits(RuleColumnWidths()[11]);
        DrawRuleColor(line, index);
        if (preset.Lines.Count > 1)
        {
            ImGui.Separator();
            var buttonWidth = UiGui.ButtonWidth("Remove");
            var available = ImGui.GetContentRegionAvail().X;
            ImGui.SetCursorPosX(ImGui.GetCursorPosX() + Math.Max(0, available - buttonWidth));
            if (UiGui.Button("Remove##focusedRule")) RemoveRule(preset, index);
        }
    }

    private static string TriggerLabel(int type) => type switch
    {
        1 => "Emote",
        2 => "Countdown",
        _ => "Proximity",
    };

    private void ClearRuleEditorState()
    {
        emoteSearchFilters.Clear();
        editingColors.Clear();
        scrollToFocusedRule = false;
    }

    private void RemoveRule(EmotePreset preset, int index)
    {
        preset.Lines.RemoveAt(index);
        focusedRule = preset.Lines[Math.Min(index, preset.Lines.Count - 1)];
        ClearRuleEditorState();
        plugin.ConfigManager.SaveCurrentAccount();
    }

    private void DrawAddRuleActions(EmotePreset preset, int index)
    {
        if (UiGui.Button("+ Add Blank Rule"))
        {
            focusedRule = new EmoteLine
            {
                TargetName = "", SlashCommand = "", WaitTimeAfter = 3, RepeatInterval = 5,
                DistanceThreshold = 5, WeatherFilter = "ALL", EmoteRange = 10,
            };
            preset.Lines.Add(focusedRule);
            scrollToFocusedRule = config.UiFocusedRuleEditor;
            plugin.ConfigManager.SaveCurrentAccount();
        }

        UiGui.SameLineIfFits(UiGui.ButtonWidth("Add Rule with Wizard", MaterialIcon.Star));
        using var action = new MaterialStyleScope();
        action.Color(ImGuiCol.Button, MaterialTheme.Current.Colors.Primary);
        action.Color(ImGuiCol.Text, MaterialTheme.Current.Colors.OnPrimary);
        if (UiGui.Button("Add Rule with Wizard", icon: MaterialIcon.Star))
            plugin.OpenSetupWizard(SetupWizardMode.AddRule, index);
    }

    private void DrawRuleType(EmoteLine line, int i, float width = -1)
    {
        // Type dropdown column
        var triggerType = line.TriggerType;
        ImGui.SetNextItemWidth(width);
        if (UiGui.Combo($"##type{i}", ref triggerType, "Proximity\0Emote\0Countdown\0"))
        {
            line.TriggerType = triggerType;
            plugin.ConfigManager.SaveCurrentAccount();
        }
        if (ImGui.IsItemHovered() && line.TriggerType == 2)
            UiGui.SetTooltip("Runs once when the party countdown reaches zero. Cancelled countdowns do not run this rule.");
    }

    private void DrawRuleAll(EmoteLine line, int i, string label = "")
    {
        // ALL checkbox column - now editable for all types
        var isAllTargets = line.TargetName == "*";
        if (UiGui.Checkbox(label + $"##all{i}", ref isAllTargets))
        {
            line.TargetName = isAllTargets ? "*" : "";
            plugin.ConfigManager.SaveCurrentAccount();
        }
    }

    private void DrawRuleTargetFirst(EmoteLine line, int i, string label = "")
    {
        // Target before command checkbox
        var targetBefore = line.TargetBeforeCommand;
        if (UiGui.Checkbox(label + $"##tgt{i}", ref targetBefore))
        {
            line.TargetBeforeCommand = targetBefore;
            plugin.ConfigManager.SaveCurrentAccount();
        }
    }

    private void DrawRuleName(EmoteLine line, int i)
    {
        var name = line.TargetName;
        var displayName = config.KrangleEnabled && name != "*" && !string.IsNullOrWhiteSpace(name)
            ? KrangleService.KrangleName(name) : name;
        var nameWidth = Math.Max(80 * MaterialTheme.Metrics.Scale, Math.Min(220 * MaterialTheme.Metrics.Scale,
            ImGui.GetContentRegionAvail().X - UiGui.ButtonWidth("K") - ImGui.GetStyle().ItemSpacing.X));
        ImGui.SetNextItemWidth(nameWidth);

        // Name field logic:
        // - ALL targets: readonly (shows "*")
        // - Specific targets: editable
        var isAllTargets = name == "*";
        var inputFlags = isAllTargets ? ImGuiInputTextFlags.ReadOnly : ImGuiInputTextFlags.None;

        // Apply krangle readonly only for non-ALL, non-empty names
        if (config.KrangleEnabled && name != "*" && !string.IsNullOrWhiteSpace(name))
        {
            inputFlags |= ImGuiInputTextFlags.ReadOnly;
        }

        if (config.KrangleEnabled && name != "*" && !string.IsNullOrWhiteSpace(name))
        {
            UiGui.InputText($"##name{i}", ref displayName, 100, inputFlags);
        }
        else
        {
            if (UiGui.InputText($"##name{i}", ref displayName, 100, inputFlags))
            {
                if (!isAllTargets)
                {
                    line.TargetName = displayName;
                    plugin.ConfigManager.SaveCurrentAccount();
                }
            }
        }
        ImGui.SameLine();
        if (UiGui.SmallButton($"K##kr{i}"))
        {
            if (name != "*" && !string.IsNullOrWhiteSpace(name))
            {
                line.TargetName = KrangleService.KrangleName(name);
                plugin.ConfigManager.SaveCurrentAccount();
            }
        }
        if (ImGui.IsItemHovered())
            UiGui.SetTooltip("Krangle this name (permanent obfuscation)");
    }

    private void DrawRuleCommand(EmoteLine line, int i)
    {
        var command = line.SlashCommand;
        var copycat = line.TriggerEmote == "COPYCAT";
        if (copycat && string.IsNullOrEmpty(command))
            command = "*";
        ImGui.SetNextItemWidth(-1);
        if (UiGui.InputText($"##cmd{i}", ref command, 100))
        {
            line.SlashCommand = command;
            plugin.ConfigManager.SaveCurrentAccount();
        }
        if (ImGui.IsItemHovered())
            UiGui.SetTooltip(copycat
                ? "COPYCAT mode - fallback command when emote copying fails or the incoming emote is already looping.\nUse media:, video:, audio:, or sound: to launch a local file."
                : "Slash command to execute.\nUse media:, video:, audio:, or sound: to launch a local file relative to the plugin config folder or by full path.");
    }

    private void DrawRuleWait(EmoteLine line, int i, float width = -1)
    {
        var wait = line.WaitTimeAfter;
        ImGui.SetNextItemWidth(width);
        if (UiGui.DragFloat($"##wait{i}", ref wait, 0.1f, 0f, 60f, "%.1f"))
        {
            line.WaitTimeAfter = wait;
            plugin.ConfigManager.SaveCurrentAccount();
        }
    }

    private void DrawRuleRepeat(EmoteLine line, int i, float width = -1)
    {
        // Repeat interval is editable for both proximity and emote types
        var repeat = line.RepeatInterval;
        ImGui.SetNextItemWidth(width);
        if (UiGui.DragFloat($"##repeat{i}", ref repeat, 0.1f, 0.1f, 300f, "%.1f"))
        {
            line.RepeatInterval = repeat;
            plugin.ConfigManager.SaveCurrentAccount();
        }
    }

    private void DrawRuleTrigger(EmoteLine line, int i, float width = -1)
    {
        if (line.TriggerType == 1)
        {
            // Emote type: show emote selector dropdown with search
            var emotes = plugin.EmoteDetectionService;
            var triggerEmote = line.TriggerEmote;
            ImGui.SetNextItemWidth(width);
            if (UiGui.BeginCombo($"##emote{i}", string.IsNullOrEmpty(triggerEmote) ? "(select)" : emotes.EmoteLabel(triggerEmote)))
            {
                if (!emoteSearchFilters.ContainsKey(i))
                    emoteSearchFilters[i] = "";
                var filter = emoteSearchFilters[i];
                ImGui.SetNextItemWidth(-1);
                if (UiGui.InputText($"##efilter{i}", ref filter, 64))
                    emoteSearchFilters[i] = filter;

                var shown = 0;
                foreach (var ec in emotes.EmoteCommands)
                {
                    var label = emotes.EmoteLabel(ec);
                    if (!label.Contains(filter, StringComparison.OrdinalIgnoreCase))
                        continue;

                    var isSelected = ec == triggerEmote;
                    if (MaterialText.Selectable(label, isSelected))
                    {
                        line.TriggerEmote = ec;
                        plugin.ConfigManager.SaveCurrentAccount();
                    }
                    if (isSelected) ImGui.SetItemDefaultFocus();

                    if (++shown > 50) break; // Limit visible items
                }
                ImGui.EndCombo();
            }
            if (ImGui.IsItemHovered())
                UiGui.SetTooltip("The emote that triggers this response (e.g. /wave)");
        }
        else if (line.TriggerType == 2)
        {
            UiGui.TextDisabled("--");
        }
        else
        {
            // Proximity type: show distance
            var dist = line.DistanceThreshold;
            ImGui.SetNextItemWidth(width);
            if (UiGui.DragFloat($"##dist{i}", ref dist, 0.1f, 0.1f, 100f, "%.1f"))
            {
                line.DistanceThreshold = dist;
                plugin.ConfigManager.SaveCurrentAccount();
            }
        }
    }

    private void DrawRuleWeather(EmoteLine line, int i, float width = -1)
    {
        // Weather column
        var weatherTypes = WeatherService.GetWeatherTypes();
        var currentWeatherIndex = weatherTypes.IndexOf(line.WeatherFilter);
        if (currentWeatherIndex == -1) currentWeatherIndex = 0; // Default to ALL

        ImGui.SetNextItemWidth(width);
        if (UiGui.Combo($"##weather{i}", ref currentWeatherIndex, weatherTypes.ToArray(), weatherTypes.Count))
        {
            line.WeatherFilter = weatherTypes[currentWeatherIndex];
            plugin.ConfigManager.SaveCurrentAccount();
        }
        if (ImGui.IsItemHovered())
            UiGui.SetTooltip("Select weather condition for this line");
    }

    private void DrawRuleEmoteRange(EmoteLine line, int i, float width = -1)
    {
        // Emote Range column (only for emote type lines)
        if (line.TriggerType == 1) // Emote type
        {
            var emoteRange = line.EmoteRange;
            ImGui.SetNextItemWidth(width);
            if (UiGui.DragFloat($"##emoteRange{i}", ref emoteRange, 0.1f, 0.1f, 100f, "%.1f"))
            {
                line.EmoteRange = emoteRange;
                plugin.ConfigManager.SaveCurrentAccount();
            }
            if (ImGui.IsItemHovered())
                UiGui.SetTooltip("Range for emote triggers in yalms");
        }
        else
        {
            // Show empty for proximity type
            UiGui.TextDisabled("--");
            if (ImGui.IsItemHovered())
                UiGui.SetTooltip("Emote range only applies to Emote type lines");
        }
    }

    private void DrawRuleGlow(EmoteLine line, int i, string label = "")
    {
        // Glow animation checkbox
        var glowEnabled = line.GlowEnabled;
        if (UiGui.Checkbox(label + $"##glow{i}", ref glowEnabled))
        {
            line.GlowEnabled = glowEnabled;
            plugin.ConfigManager.SaveCurrentAccount();
        }
    }

    private void DrawRuleColor(EmoteLine line, int i)
    {
        // Color picker (only enabled if glow is enabled)
        var glowColor = line.GlowColor;
        var colorId = $"##color_line{i}";

        var modifiedColor = DrawColorPicker(colorId, ref glowColor, readOnly: !line.GlowEnabled);
        if (modifiedColor)
        {
            Plugin.Log.Debug($"[HFH] Color changed for rule {i}");
            line.GlowColor = glowColor;
            plugin.ConfigManager.SaveCurrentAccount();
        }
    }

    public void Dispose()
    {
    }

    private static float[] RuleColumnWidths()
    {
        var scale = MaterialTheme.Metrics.Scale;
        var style = ImGui.GetStyle();
        float[] minimums = [112, 42, 42, 128, 158, 90, 87, 110, 123, 96, 46, 76, 68];
        var widths = RuleColumns.Select((label, i) =>
            Math.Max(minimums[i] * scale, MaterialText.Measure(UiText.T(label)).X + style.ItemInnerSpacing.X)).ToArray();
        var comboChrome = ImGui.GetFrameHeight() + 2 * style.FramePadding.X;
        widths[0] = Math.Max(widths[0], new[] { "Proximity", "Emote", "Countdown" }
            .Max(label => MaterialText.Measure(UiText.T(label)).X) + comboChrome);
        widths[3] = Math.Max(widths[3], 80 * scale + UiGui.ButtonWidth("K") + style.ItemSpacing.X);
        widths[8] = Math.Max(widths[8], WeatherService.GetWeatherTypes()
            .Max(label => MaterialText.Measure(UiText.T(label)).X) + comboChrome);
        widths[11] = Math.Max(widths[11], 60 * scale + style.ItemSpacing.X
            + Math.Max(MaterialText.Measure(UiText.T("No Colour")).X, MaterialText.Measure("#FFFFFF").X));
        return widths;
    }

    private static void HelpMarker(string desc)
    {
        ImGui.SameLine();
        UiGui.TextDisabled("(?)");
        if (ImGui.IsItemHovered())
        {
            ImGui.BeginTooltip();
            ImGui.PushTextWrapPos(ImGui.GetFontSize() * 20.0f);
            UiGui.TextUnformatted(desc);
            ImGui.PopTextWrapPos();
            ImGui.EndTooltip();
        }
    }

    private bool DrawIconInputs(string label, ref string value, string fallback)
    {
        var updated = false;
        var glyph = value;
        ImGui.SetNextItemWidth(80);
        if (UiGui.InputText($"{label} Icon##hfh", ref glyph, 8))
        {
            value = SanitizeIconInput(glyph, fallback);
            updated = true;
        }
        ImGui.SameLine();
        UiGui.TextDisabled(UiText.F("Shown when HFH is {0}", UiText.T(label)));

        var code = FormatIconCode(value);
        ImGui.SetNextItemWidth(160);
        if (UiGui.InputText($"{label} Icon Code##hfh", ref code, 64))
        {
            var parsed = ParseIconCode(code, value);
            value = SanitizeIconInput(parsed, fallback);
            updated = true;
        }

        return updated;
    }

    private static string SanitizeIconInput(string value, string fallback)
    {
        if (string.IsNullOrWhiteSpace(value))
            return fallback;

        var trimmed = value.Trim();
        return trimmed.Length > 3 ? trimmed[..3] : trimmed;
    }

    private static string FormatIconCode(string value)
    {
        if (string.IsNullOrEmpty(value)) return string.Empty;

        var sb = new StringBuilder();
        foreach (var rune in value.EnumerateRunes())
        {
            if (sb.Length > 0) sb.Append(' ');
            sb.Append("\\u");
            sb.Append(rune.Value.ToString("X4", CultureInfo.InvariantCulture));
        }

        return sb.ToString();
    }

    private static string ParseIconCode(string input, string fallback)
    {
        if (string.IsNullOrWhiteSpace(input))
            return fallback;

        var parts = input.Split(new[] { ' ', ',', ';' }, StringSplitOptions.RemoveEmptyEntries);
        var sb = new StringBuilder();
        foreach (var part in parts)
        {
            if (sb.Length >= 3) break;

            var token = part.Trim();
            if (token.StartsWith("\\u", StringComparison.OrdinalIgnoreCase))
                token = token[2..];
            else if (token.StartsWith("u", StringComparison.OrdinalIgnoreCase))
                token = token[1..];
            else if (token.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
                token = token[2..];

            if (int.TryParse(token, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var codepoint))
            {
                sb.Append(char.ConvertFromUtf32(codepoint));
            }
        }

        return sb.Length == 0 ? fallback : sb.ToString();
    }

    private const string IconGuideUrl = "https://na.finalfantasyxiv.com/lodestone/character/22423564/blog/4393835";

    /// <summary>
    /// Color picker based on Honorific (Caraxi)'s DrawColorPicker method with proper state management
    /// </summary>
    private bool DrawColorPicker(string id, ref Vector3? color, bool readOnly = false)
    {
        var modified = false;
        var displayText = color == null ? UiText.T("No Colour") : PulseTitle.ColorToHex(color);
        
        // Show color button with current color preview
        var buttonColor = color ?? new Vector3(1, 1, 1);
        var buttonClicked = ImGui.ColorButton(id, new Vector4(buttonColor, 1), ImGuiColorEditFlags.None, new Vector2(60, 20));
        
        if (buttonClicked)
        {
            if (!readOnly)
            {
                // Initialize editing color when opening popup
                editingColors[id] = color ?? new Vector3(1, 1, 1);
                ImGui.OpenPopup($"##{id}_popup");
            }
            else
            {
                // Read-only - silently ignore
            }
        }
        
        if (ImGui.IsItemHovered())
        {
            UiGui.SetTooltip(readOnly ? "Glow is disabled for this rule." : "Click to change color");
        }
        
        ImGui.SameLine();
        UiGui.Text(displayText);

        // Keep the wrapped popup usable after its opening frame in every locale.
        var scale = MaterialTheme.Metrics.Scale;
        var popupWidth = Math.Max(360 * scale, UiGui.ButtonWidth("Clear") + 240 * scale
            + ImGui.GetStyle().ItemSpacing.X + 2 * ImGui.GetStyle().WindowPadding.X);
        ImGui.SetNextWindowSize(new Vector2(popupWidth, 0));
        bool glowPopupOpen;
        using (MaterialSkin.BackdropStyle(popup: true))
            glowPopupOpen = ImGui.BeginPopup($"##{id}_popup");
        if (glowPopupOpen)
        {
            MaterialSkin.Backdrop();
            // Use the maintained editing color
            if (!editingColors.ContainsKey(id))
                editingColors[id] = color ?? new Vector3(1, 1, 1);
            
            var editingColour = editingColors[id];
            
            // Clear button
            if (UiGui.Button("Clear"))
            {
                color = null;
                modified = true;
                ImGui.CloseCurrentPopup();
            }
            
            if (ImGui.IsItemHovered())
            {
                UiGui.SetTooltip("Clear selected colour");
            }
            
            ImGui.SameLine();
            
            // Color picker - this will update the editing color in real-time
            ImGui.SetNextItemWidth(240 * scale);
            if (ImGui.ColorPicker3($"##ColorPick", ref editingColour, ImGuiColorEditFlags.NoSidePreview | ImGuiColorEditFlags.NoSmallPreview))
            {
                // Update the stored editing color for real-time preview
                editingColors[id] = editingColour;
            }
            
            // Confirm button
            if (UiGui.Button("Confirm"))
            {
                color = editingColour;
                modified = true;
                ImGui.CloseCurrentPopup();
            }
            
            ImGui.EndPopup();
        }
        
        return modified;
    }
}
