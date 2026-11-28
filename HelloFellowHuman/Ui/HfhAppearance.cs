using Dalamud.Interface.ManagedFontAtlas;
using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Numerics;
using AethertekUI;
using AethertekUI.Dalamud;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Windowing;
using Dalamud.Interface;
using Dalamud.Interface.ImGuiFileDialog;

namespace HelloFellowHuman.Ui;

internal sealed class HfhAppearance : IDisposable
{
    private readonly System.Collections.Generic.Dictionary<Dalamud.Interface.Windowing.IWindow, AethertekUI.MaterialWindowOpacity> windowOpacities = new();
    private readonly AethertekUI.MaterialWindowOpacity fontStatusOpacity = new();
    private readonly Plugin plugin;
    private MaterialTextHost shapedText = null!;
    private UiText text;
    private HfhFonts fonts = null!;
    private (bool Config, bool Compact) loadedFontViews;
    private MaterialTheme theme;
    private readonly Dictionary<Dalamud.Interface.Windowing.Window, AethertekUI.Dalamud.MaterialAppearanceTitleBar> appearanceTitleBars = new();
    private readonly MaterialWindowFold fontStatusMotion = new();
    private readonly MaterialWindowDecorations fontStatusDecorations = new();
    private readonly MaterialOptions<string> languages = new(UiText.Languages.Select(l => new MaterialOption<string>(l.Code, l.Code, l.Name)).ToArray());
    private string appliedLanguage = "";
    private string loadedFontLanguage = "";
    private uint appliedAccent;
    private Vector3 accentDraft;
    private MaterialColorSettings colorDraft = new();
    private MaterialColorSettings? appliedSavedColors;
    private MaterialColorSettings? appliedColors;
    private int checkedGeneration = -1;
    private int checkedHindiGeneration = -1;
    private bool fontIssueLogged;
    private MaterialUiSoundPlayer? uiSoundPlayer;
    private readonly Dictionary<Window, TitleBarButton> soundTitleButtons = new();

    private readonly FileDialogManager imagePicker = new();
    private bool backgroundImagePickerOpen;
    private MaterialGlassRenderer? backgroundGlass;
    private bool backgroundWasBlurred;
    internal bool BackgroundEnabled => plugin.Configuration.UiStylingEnabled &&
        (colorDraft.HasBackgroundBlur(colorDraft.Mode) || colorDraft.Mode == MaterialColorMode.Glassmorphism && colorDraft.GlassBackground == MaterialGlassBackground.Image);

    private void RefreshUiText()
    {
        var language = UiText.Languages.Any(l => l.Code == plugin.Configuration.UiLanguage) ? plugin.Configuration.UiLanguage : "en";
        if (language == appliedLanguage) return;
        text.Dispose();
        text = new(language, PushFont);
        appliedLanguage = language;
    }

    private void Apply(bool configOpen)
    {
        var views = (Config: configOpen, Compact: configOpen && plugin.Configuration.UiCompact);
        if (fonts is null || loadedFontLanguage != appliedLanguage || loadedFontViews != views)
        {
            fonts?.Dispose();
            fonts = null!;
            if (loadedFontLanguage != appliedLanguage)
            {
                shapedText?.Dispose();
                shapedText = null!;
            }
            shapedText ??= new(Plugin.TextureProvider);
            var ranges = text.GlyphRanges();
            var roles = views.Config
                ? views.Compact
                    ? new[] { UiFontRole.Body, UiFontRole.BodyStrong, UiFontRole.CompactTitle, UiFontRole.CompactPaneHeading }
                    : new[] { UiFontRole.Body, UiFontRole.BodyStrong, UiFontRole.Title, UiFontRole.PaneHeading }
                : [UiFontRole.Body];
            var atlas = Plugin.PluginInterface.UiBuilder.CreateFontAtlas(FontAtlasAutoRebuildMode.OnNewFrame, true, "Hello Fellow Human UI");
            fonts = new(atlas, ranges, appliedLanguage, Plugin.PluginInterface.AssemblyLocation.DirectoryName!, roles);
            loadedFontLanguage = appliedLanguage;
            loadedFontViews = views;
            checkedGeneration = -1;
            checkedHindiGeneration = -1;
            fontIssueLogged = false;
        }
        var savedColors = plugin.Configuration.UiColors ?? new MaterialColorSettings();
        if (savedColors != appliedSavedColors)
        {
            colorDraft = savedColors;
            appliedSavedColors = savedColors;
        }
        if (theme is null || appliedAccent != (plugin.Configuration.UiAccentRgb & 0xFFFFFF) || colorDraft != appliedColors)
        {
            appliedAccent = plugin.Configuration.UiAccentRgb & 0xFFFFFF;
            appliedColors = colorDraft;
            theme = HfhPresentation.Theme(appliedAccent, colorDraft);
            theme.Feedback = PlayLcarsSound;
            var rgb = HfhPresentation.Rgb(appliedAccent);
            accentDraft = new(rgb.X, rgb.Y, rgb.Z);
        }
        theme.HighlightContrastPercent = plugin.Configuration.UiHighlightContrastPercent;
        theme.Density = plugin.Configuration.UiCompact ? MaterialDensity.Compact : MaterialDensity.Standard;
        if (!LcarsActive || plugin.Configuration.UiLcarsSoundsMuted) ReleaseUiSounds();
    }

    internal void Draw(WindowSystem windows)
    {
        try { DrawCore(windows); }
        catch { backgroundGlass?.EndFrame(false); throw; }
    }

    private void DrawCore(WindowSystem windows)
    {
        RefreshUiText();
        var hasWindows = windows.Windows.Any(window => window.IsOpen);
        if (!hasWindows && !backgroundImagePickerOpen)
        {
            if (fonts is not null) ReleaseWindowResources();
            return;
        }

        Apply(windows.Windows.Any(window => window.IsOpen && window is Windows.ConfigWindow));
        using var resources = text.Enter();
        using var shaping = shapedText.Push();
        if (fonts.Ready && checkedHindiGeneration != fonts.Generation)
        {
            var generation = fonts.Generation;
            var hindiAvailable = true;
            foreach (var size in fonts.Roles.Select(role => HfhPresentation.FontSizes[(int)role]).Distinct())
                hindiAvailable &= shapedText.Renderer.TryCheckGlyphs(["हिन्दी"], size * ImGuiHelpers.GlobalScale, out _);
            languages.Replace(UiText.Languages.Select(l => new MaterialOption<string>(l.Code, l.Code,
                l.Code == "hi" && !hindiAvailable ? "Hindi (unavailable)" : l.Name, l.Code == "hi" && !hindiAvailable)).ToArray());
            checkedHindiGeneration = generation;
        }
        if (fonts.Ready && checkedGeneration != fonts.Generation)
        {
            try
            {
                var generation = fonts.Generation;
                foreach (var size in fonts.Roles.Select(role => HfhPresentation.FontSizes[(int)role]).Distinct())
                    shapedText.Renderer.CheckGlyphs(text.RequiredText, size * ImGuiHelpers.GlobalScale);
                fonts.CheckGlyphs(text.RequiredText);
                checkedGeneration = generation;
            }
            catch (Exception ex)
            {
                if (!fontIssueLogged) { Plugin.Log.Error(ex, "[HFH] Required UI glyph coverage failed."); fontIssueLogged = true; }
            }
        }
        using var palette = MaterialTheme.Push(theme, ImGuiHelpers.GlobalScale,
            plugin.Configuration.UiStylingEnabled ? MaterialStyleMode.ColorsOnly : MaterialStyleMode.Native);
        using var chrome = plugin.Configuration.UiStylingEnabled ? MaterialWindowChrome.Push() : default;
        if (!fonts.Ready || checkedGeneration != fonts.Generation)
        {
            backgroundGlass?.EndFrame(false);
            if (!fontIssueLogged && fonts.LoadException is { } error) { Plugin.Log.Error(error, "[HFH] Required UI fonts failed to load."); fontIssueLogged = true; }
            ImGui.SetNextWindowSize(new Vector2(460 * ImGuiHelpers.GlobalScale, 0));
            fontStatusMotion.PreDraw("Hello Fellow Human##FontStatus", null, null, reducedMotion: !plugin.Configuration.UiStylingEnabled,
                prepareDecorations: plugin.Configuration.UiStylingEnabled ? fontStatusDecorations.Prepare : null);
            try
            {
                bool visible;
                using (MaterialSkin.BackdropStyle())
                    visible = ImGui.Begin("Hello Fellow Human##FontStatus", ImGuiWindowFlags.AlwaysAutoResize |
                        (plugin.Configuration.UiWindowsLocked ? ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoResize : ImGuiWindowFlags.None));
                if (visible)
                {
                    MaterialSkin.Backdrop();
                    if (plugin.Configuration.UiStylingEnabled) fontStatusDecorations.Paint();
                    var loading = fonts.LoadException is null && !fontIssueLogged;
                    if (appliedLanguage == "hi")
                    {
                        ImGui.TextWrapped(loading ? "Loading Hindi UI fonts..." : "Hindi UI fonts are unavailable. See the plugin log.");
                        if (!loading && ImGui.Button("Use English")) { plugin.Configuration.UiLanguage = "en"; plugin.SaveConfig(); }
                    }
                    else MaterialText.TextWrapped(UiText.T(loading ? "Loading UI fonts..." : "UI fonts failed to load. See the plugin log."));
                }
            }
            finally
            {
                ImGui.End();
                if (plugin.Configuration.UiStylingEnabled) fontStatusDecorations.Paint();
                fontStatusMotion.PostDraw();
                ApplyWindowOpacity(fontStatusOpacity, "Hello Fellow Human##FontStatus");
            }
            return;
        }
        if (!hasWindows)
        {
            DisposeBackgroundGlass();
            ReleaseUiSounds();
            using var pickerBody = fonts.Push(UiFontRole.Body);
            using var pickerBackground = MaterialSkin.PushBackgroundRenderer(null, false, 0);
            imagePicker.Draw();
            return;
        }

        var blur = plugin.Configuration.UiStylingEnabled && colorDraft.HasBackgroundBlur(colorDraft.Mode);
        var image = plugin.Configuration.UiStylingEnabled && colorDraft.Mode == MaterialColorMode.Glassmorphism &&
            colorDraft.GlassBackground == MaterialGlassBackground.Image;
        if (blur || image)
        {
            backgroundGlass ??= new(Plugin.PluginInterface, Plugin.Log);
            if (backgroundWasBlurred && !blur) backgroundGlass.ReleaseResources();
            backgroundGlass.BeginFrame(blur, image);
            backgroundGlass.ConfigureImage(Plugin.TextureProvider, image, plugin.Configuration.UiColors?.GlassImagePath);
            backgroundWasBlurred = blur;
        }
        else
        {
            DisposeBackgroundGlass();
        }
        var restoreBackground = blur || image
            ? windows.Windows.Where(window => (window.Flags & ImGuiWindowFlags.NoBackground) == 0).ToArray()
            : Array.Empty<Window>();
        var completed = false;
        using (MaterialSkin.PushBackgroundRenderer(blur || image ? backgroundGlass : null, blur, colorDraft.BackgroundBlurPercent / 100f))
        {
            try
            {
                using var style = new MaterialStyleScope();
                var s = ImGuiHelpers.GlobalScale;
                if (plugin.Configuration.UiStylingEnabled)
                {
                    style.Style(ImGuiStyleVar.WindowPadding, new Vector2(plugin.Configuration.UiCompact ? 14 : 17) * s);
                    style.Style(ImGuiStyleVar.ItemSpacing, new Vector2(plugin.Configuration.UiCompact ? 8 : 12, plugin.Configuration.UiCompact ? 5 : 10) * s);
                    style.Style(ImGuiStyleVar.FramePadding, new Vector2(plugin.Configuration.UiCompact ? 10 : 14, plugin.Configuration.UiCompact ? 4 : 7) * s);
                    style.Style(ImGuiStyleVar.CellPadding, new Vector2(plugin.Configuration.UiCompact ? 6 : 10, plugin.Configuration.UiCompact ? 4 : 8) * s);
                    style.Style(ImGuiStyleVar.FrameRounding, 4 * s);
                    style.Style(ImGuiStyleVar.ChildRounding, 4 * s);
                }
                using var body = fonts.Push(UiFontRole.Body);
                using var nativeButtons = MaterialLcars.NativeButtonStyle();
                if (LcarsActive)
                {
                    style.Color(ImGuiCol.CheckMark, MaterialLcars.ControlBlue);
                    style.Color(ImGuiCol.SliderGrab, MaterialLcars.ControlBlue);
                    style.Color(ImGuiCol.SliderGrabActive, MaterialLcars.ControlBlue);
                }
                PrepareAppearanceTitleBars(windows);
                foreach (var window in windows.Windows) window.AllowBackgroundBlur = false;
                foreach (var window in restoreBackground) window.Flags |= ImGuiWindowFlags.NoBackground;
                using (MaterialSkin.BackdropStyle())
                    windows.Draw();
                foreach (var (window, titlebar) in appearanceTitleBars)
                {
                    PrepareBackgroundOpacity(window);
                    titlebar.DrawPopups();
                }
                foreach (var window in windows.Windows)
                {
                    if (!windowOpacities.TryGetValue(window, out var opacity))
                        windowOpacities.Add(window, opacity = new());
                    ApplyWindowOpacity(opacity, window.WindowName);
                }
                completed = true;
            }
            finally
            {
                foreach (var window in restoreBackground) window.Flags &= ~ImGuiWindowFlags.NoBackground;
                backgroundGlass?.EndFrame((blur || image) && completed);
            }
        }
        if (backgroundImagePickerOpen)
            using (fonts.Push(UiFontRole.Body)) imagePicker.Draw();
    }

    private bool DrawColourEditor(string id)
    {
        var contrast = plugin.Configuration.UiHighlightContrastPercent;
        MaterialText.Text(UiText.T("Highlight contrast"), System.Math.Max(1f, ImGui.GetContentRegionAvail().X));
        ImGui.SetNextItemWidth(MaterialLayout.FitNextItemWidth(280 * MaterialTheme.Metrics.Scale, 120 * MaterialTheme.Metrics.Scale));
        var changed = false;
        using (var field = MaterialSkin.NativeFieldStyle())
        {
            if (ImGui.SliderInt("##UiHighlightContrastPercent", ref contrast, 0, 100, "%d%%", ImGuiSliderFlags.AlwaysClamp))
                plugin.Configuration.UiHighlightContrastPercent = contrast;
            changed = ImGui.IsItemDeactivatedAfterEdit();
        }
        MaterialText.Text(UiText.T("Makes controls and selection states more distinct."), System.Math.Max(1f, ImGui.GetContentRegionAvail().X));
        ImGui.Spacing();
        changed |= MaterialAppearanceSelector.DrawColors(id, ref colorDraft, ref accentDraft,
            new(UiText.T("Color"), UiText.T("Language"), UiText.T("Teal"), UiText.T("Blue"), UiText.T("Pink"), UiText.T("Custom RGB")),
            new(UiText.T("Auto"), UiText.T("Picker"), UiText.T("Default"), UiText.T("Background, controls and text follow your theme."),
                UiText.T("Theme colour"), UiText.T("Choose each colour independently."), UiText.T("Background"), UiText.T("Controls"),
                UiText.T("Text"), UiText.T("Aa  Preview text"), UiText.T("Control"),
                UiText.T("Switch to Picker to set each colour yourself."), UiText.T("Switch back to Auto to use the automatic theme."))
                {
                    Lcars = UiText.T("LCARS"), LcarsHelp = UiText.T("LCARS panels, bars and controls"),
                    LcarsBar1 = UiText.T("LCARS bar 1"), LcarsBar2 = UiText.T("LCARS bar 2"), LcarsBar3 = UiText.T("LCARS bar 3"),
                    Glassmorphism = UiText.T("Glassmorphism"), Spatial = UiText.T("Spatial"), Cyberpunk = UiText.T("Cyberpunk"),
                    Reset = UiText.T("Reset"), ResetColors = UiText.T("Reset colours"),
                    Animation = UiText.T("Animation"), AnimationSpeed = UiText.T("Animation speed (0.1–10x; default 1x)"),
                    WaveColors = UiText.T("Wave colours"), GlassWave1 = UiText.T("Wave colour 1"),
                    GlassWave2 = UiText.T("Wave colour 2"), GlassWave3 = UiText.T("Wave colour 3"), ResetWaveColors = UiText.T("Reset wave colours"),
                        BackgroundMode = UiText.T("Background mode"), Waves = UiText.T("Waves"), Lights = UiText.T("Lights"), Image = UiText.T("Image"),
                        LightEffect = UiText.T("Light effect"), AmbientGlows = UiText.T("Ambient glows"), SweepingBeams = UiText.T("Sweeping beams"),
                        PointerGlow = UiText.T("Mouse-following glow"), ImageFile = UiText.T("Image file"), BrowseImage = UiText.T("Browse..."),
                        LoadImage = UiText.T("Load image"), ImageHelp = UiText.T("The image fills the window. Blur (%) applies to the image."),
                        LightColors = UiText.T("Light colours"), GlassLight1 = UiText.T("Light colour 1"), GlassLight2 = UiText.T("Light colour 2"),
                        GlassLight3 = UiText.T("Light colour 3"), ResetLightColors = UiText.T("Reset light colours"),
                        BackgroundBlur = UiText.T("Background blur"), BlurPercent = UiText.T("Blur (%)"),
                },
            new MaterialColorSettings(), MaterialColorSettings.Rgb(HfhPresentation.ReferenceAccent),
            BrowseImage, plugin.Configuration.UiCompact ? 298 : 316);
        DrawScreenshotPause("colour");
        if (backgroundGlass?.ImageProblem is { } problem) UiGui.TextWrapped(problem);
        if (!changed) return false;
        plugin.Configuration.UiColors = colorDraft;
        plugin.Configuration.UiAccentRgb = MaterialColorSettings.ToRgb(accentDraft);
        return true;
    }

    internal void DrawSelector()
    {
        var language = appliedLanguage;
        using var controls = MaterialControls.Push(HfhPresentation.Controls());
        var colorChanged = DrawColourEditor("appearance");
        var languageChanged = MaterialAppearanceSelector.DrawLanguage("appearance", ref language, languages, 140);
        if (languageChanged) plugin.Configuration.UiLanguage = language;
        if (colorChanged || languageChanged) plugin.SaveConfig();
    }

    internal float LanguageWidth()
    {
        var metrics = HfhPresentation.Controls();
        return Math.Max(140 * MaterialTheme.Metrics.Scale, MathF.Ceiling(MaterialText.Measure(languages.LabelFor(appliedLanguage, "Select...")).X
            + metrics.Height + 3 * metrics.Gap + Math.Min(metrics.IconSize, metrics.Height)));
    }

    internal void DrawAccent()
    {
        using var controls = MaterialControls.Push(HfhPresentation.Controls());
        if (!MaterialAppearanceSelector.DrawAccent("appearance", ref accentDraft,
            new(UiText.T("Color"), UiText.T("Language"), UiText.T("Teal"), UiText.T("Blue"), UiText.T("Pink"), UiText.T("Custom RGB")), HfhPresentation.ControlHeight)) return;
        plugin.Configuration.UiAccentRgb = ((uint)Math.Clamp((int)MathF.Round(accentDraft.X * 255), 0, 255) << 16)
            | ((uint)Math.Clamp((int)MathF.Round(accentDraft.Y * 255), 0, 255) << 8) | (uint)Math.Clamp((int)MathF.Round(accentDraft.Z * 255), 0, 255);
        plugin.SaveConfig();
    }

    internal void DrawLanguage()
    {
        var language = appliedLanguage;
        using var controls = MaterialControls.Push(HfhPresentation.Controls());
        if (!MaterialAppearanceSelector.DrawLanguage("appearance", ref language, languages, 140)) return;
        plugin.Configuration.UiLanguage = language;
        plugin.SaveConfig();
    }

    internal UiText.Scope EnterText() => text.Enter();

    internal HfhAppearance(Plugin plugin)
    {
        this.plugin = plugin;
        appliedLanguage = UiText.Languages.Any(l => l.Code == plugin.Configuration.UiLanguage) ? plugin.Configuration.UiLanguage : "en";
        text = new(appliedLanguage, PushFont);
        appliedAccent = plugin.Configuration.UiAccentRgb & 0xFFFFFF;
        colorDraft = plugin.Configuration.UiColors ?? new MaterialColorSettings();
        appliedSavedColors = appliedColors = colorDraft;
        theme = HfhPresentation.Theme(appliedAccent, colorDraft);
        theme.Feedback = PlayLcarsSound;
        var rgb = HfhPresentation.Rgb(appliedAccent);
        accentDraft = new(rgb.X, rgb.Y, rgb.Z);
        Plugin.PluginInterface.UiBuilder.ResizeBuffers += ReleaseBackgroundResources;
    }
    private IDisposable PushFont(UiFontRole role) => fonts.Push(role);

    private void DisposeBackgroundGlass()
    {
        backgroundGlass?.Dispose();
        backgroundGlass = null;
        backgroundWasBlurred = false;
    }

    private void ReleaseUiSounds()
    {
        uiSoundPlayer?.Dispose();
        uiSoundPlayer = null;
    }

    private void ReleaseWindowResources()
    {
        DisposeBackgroundGlass();
        ReleaseUiSounds();
        fonts?.Dispose();
        fonts = null!;
        shapedText?.Dispose();
        shapedText = null!;
        text.ReleaseFontText();
        theme = null!;
    }

    private void ReleaseBackgroundResources() => backgroundGlass?.ReleaseResources();

    private bool LcarsActive => plugin.Configuration.UiStylingEnabled && plugin.Configuration.UiColors?.Mode == MaterialColorMode.Lcars;

    internal bool TryApplyCommand(string arguments)
    {
        switch (arguments.Trim().ToLowerInvariant())
        {
            case "lock": plugin.Configuration.UiWindowsLocked = true; break;
            case "unlock": plugin.Configuration.UiWindowsLocked = false; break;
            case "style": case "styling": SetStyling(!plugin.Configuration.UiStylingEnabled); return true;
            case "style on": case "styling on": SetStyling(true); return true;
            case "style off": case "styling off": SetStyling(false); return true;
            default: return false;
        }
        plugin.SaveConfig();
        return true;
    }

    private void SetStyling(bool enabled)
    {
        plugin.Configuration.UiStylingEnabled = enabled;
        if (!enabled) ReleaseUiSounds();
        plugin.SaveConfig();
    }



    private void PlayLcarsSound(MaterialUiSoundCue cue)
    {
        if (!LcarsActive || plugin.Configuration.UiLcarsSoundsMuted) return;
        (uiSoundPlayer ??= new MaterialUiSoundPlayer()).TryPlay(cue);
    }

    internal void SetLcarsSounds(bool enabled)
    {
        plugin.Configuration.UiLcarsSoundsMuted = !enabled;
        if (!enabled) ReleaseUiSounds();
        plugin.SaveConfig();
    }

    private void DrawLcarsSounds()
    {
        MaterialSettings.Section(UiText.T("LCARS UI sounds"));
        ImGui.BeginDisabled(!LcarsActive);
        try
        {
            var enabled = !plugin.Configuration.UiLcarsSoundsMuted;
            if (UiGui.Checkbox("UI sounds", ref enabled)) SetLcarsSounds(enabled);
            UiGui.TextWrapped("Custom UI tones. The titlebar speaker toggles the same setting.");
            ImGui.BeginDisabled(plugin.Configuration.UiLcarsSoundsMuted);
            try
            {
                var activeTheme = MaterialTheme.Current;
                var feedback = activeTheme.Feedback;
                bool preview;
                try { activeTheme.Feedback = null; preview = UiGui.Button("Preview sound"); }
                finally { activeTheme.Feedback = feedback; }
                MaterialLcars.Feedback(preview, MaterialUiSoundCue.Preview);
            }
            finally { ImGui.EndDisabled(); }
            if (uiSoundPlayer?.Error is not null) UiGui.TextWrapped("Audio output is unavailable.");
        }
        finally { ImGui.EndDisabled(); }
        if (!LcarsActive) UiGui.TextDisabled("Select LCARS to use UI sounds.");
        else if (plugin.Configuration.UiLcarsSoundsMuted) UiGui.TextDisabled("Turn on UI sounds to preview.");
    }

    public void Dispose()
    {
        Plugin.PluginInterface.UiBuilder.ResizeBuffers -= ReleaseBackgroundResources;
        imagePicker.Reset();
        ReleaseWindowResources();
        text.Dispose();
    }

    internal void PrepareBackgroundOpacity(Window window, bool appearing = false)
    {
        if (backgroundGlass == null) return;
        var nativeOwner = ImGuiP.FindWindowByName(window.WindowName);
        appearing |= !nativeOwner.IsNull && nativeOwner.Appearing;
        backgroundGlass.Opacity = !plugin.Configuration.UiTransparencyEnabled ? 1 : appearing || !windowOpacities.TryGetValue(window, out var opacity)
            ? plugin.Configuration.UiWindowOpacityPercent / 100f : opacity.CurrentOpacity;
    }

    internal void ApplyWindowOpacity(AethertekUI.MaterialWindowOpacity opacity, string windowName)
    {
        var config = plugin.Configuration;
        opacity.Apply(windowName, config.UiWindowOpacityPercent / 100f, config.UiTransparencyEnabled,
            config.UiAutoFade, config.UiFadedOpacityPercent / 100f, config.UiUnfocusedDelaySeconds);
    }

    internal void DrawTransparencyToggle()
    {
        var enabled = plugin.Configuration.UiTransparencyEnabled;
        if (UiGui.Checkbox("Transparency###window-transparency-main", ref enabled))
        { plugin.Configuration.UiTransparencyEnabled = enabled; plugin.SaveConfig(); }
    }

    internal void DrawWindowSettings()
    {
        var styling = plugin.Configuration.UiStylingEnabled;
        if (MaterialSelection.Checkbox("UI styling", UiText.T("UI styling"), ref styling, Math.Max(1, ImGui.GetContentRegionAvail().X))) SetStyling(styling);
        var locked = plugin.Configuration.UiWindowsLocked;
        if (MaterialSelection.Checkbox("Lock window movement and resizing", UiText.T("Lock window movement and resizing"), ref locked, Math.Max(1, ImGui.GetContentRegionAvail().X)))
        { plugin.Configuration.UiWindowsLocked = locked; plugin.SaveConfig(); }
        var showTitlebarStatus = plugin.Configuration.UiShowTitlebarStatus;
        if (UiGui.Checkbox(UiText.T("Show titlebar status") + "###UiShowTitlebarStatus", ref showTitlebarStatus))
        { plugin.Configuration.UiShowTitlebarStatus = showTitlebarStatus; plugin.SaveConfig(); }
        var detailedTitlebarStatus = plugin.Configuration.UiDetailedTitlebarStatus;
        if (UiGui.Checkbox(UiText.T("Detailed titlebar status") + "###UiDetailedTitlebarStatus", ref detailedTitlebarStatus))
        { plugin.Configuration.UiDetailedTitlebarStatus = detailedTitlebarStatus; plugin.SaveConfig(); }
        var config = plugin.Configuration;
        var changed = false;
        var compactVisible = config.UiCompactVisibleOnMainWindow;
        if (UiGui.Checkbox("Compact visible on main window###window-compact-visible", ref compactVisible))
        { config.UiCompactVisibleOnMainWindow = compactVisible; changed = true; }
        var transparencyVisible = config.UiTransparencyVisibleOnMainWindow;
        if (UiGui.Checkbox("Transparency visible on main window###UiTransparencyVisibleOnMainWindowSettings", ref transparencyVisible))
        { config.UiTransparencyVisibleOnMainWindow = transparencyVisible; changed = true; }
        var languageVisible = config.UiLanguageVisibleOnMainWindow;
        if (UiGui.Checkbox("Language visible on main window###window-language-visible", ref languageVisible))
        { config.UiLanguageVisibleOnMainWindow = languageVisible; changed = true; }
        if (changed) plugin.SaveConfig();
        DrawTransparencySettings();
        DrawLcarsSounds();
    }

    private void PrepareAppearanceTitleBars(Dalamud.Interface.Windowing.WindowSystem windows)
    {
        foreach (var window in windows.Windows.OfType<Dalamud.Interface.Windowing.Window>())
        {
            if ((window.Flags & ImGuiWindowFlags.NoTitleBar) != 0) continue;
            if (!appearanceTitleBars.ContainsKey(window))
            {
                var actions = AethertekUI.Dalamud.MaterialAppearanceTitleBar.Register(window,
                    () => new(UiText.T("Language"), UiText.T("Compact mode"), UiText.T("Transparency"), UiText.T("Color")),
                    DrawLanguage,
                    () => { plugin.Configuration.UiCompact = !plugin.Configuration.UiCompact; plugin.SaveConfig(); },
                    DrawTransparencySettings, DrawTitleBarColour,
                    () =>
                    {
                        plugin.Configuration.KrangleEnabled = !plugin.Configuration.KrangleEnabled;
                        plugin.SaveConfig();
                        global::HelloFellowHuman.Services.KrangleService.ClearCache();
                    },
                    () => UiText.T("Krangle") + ": " + UiText.T(plugin.Configuration.KrangleEnabled ? "Yes" : "No"),
                    () => window is global::HelloFellowHuman.Windows.ConfigWindow
                        ? new(plugin.Configuration.UiLanguageVisibleOnMainWindow, plugin.Configuration.UiCompactVisibleOnMainWindow,
                            plugin.Configuration.UiTransparencyVisibleOnMainWindow, true)
                        : new(true, true, true, true));
                actions.RegisterWindowControls(() => SetStyling(!plugin.Configuration.UiStylingEnabled),
                    () => UiText.T(plugin.Configuration.UiStylingEnabled ? "Use native UI" : "Use styled UI"),
                    () => { plugin.Configuration.UiWindowsLocked = !plugin.Configuration.UiWindowsLocked; plugin.SaveConfig(); },
                    () => UiText.T(plugin.Configuration.UiWindowsLocked ? "Unlock windows" : "Lock windows"));
                appearanceTitleBars.Add(window, actions);
            }
            appearanceTitleBars[window].RefreshVisibility();
            appearanceTitleBars[window].SetLcarsIcons(LcarsActive);
            if (!soundTitleButtons.TryGetValue(window, out var sound))
            {
                sound = new TitleBarButton
                {
                    Priority = (int)Math.Max(int.MinValue + 1L, window.TitleBarButtons.Select(static button => (long)button.Priority).DefaultIfEmpty(0).Min() - 1),
                    IconOffset = new(2, 1),
                    Click = mouse => { if (mouse == ImGuiMouseButton.Left && LcarsActive) SetLcarsSounds(plugin.Configuration.UiLcarsSoundsMuted); },
                    ShowTooltip = () => MaterialText.SetTooltip(UiText.T(plugin.Configuration.UiLcarsSoundsMuted ? "UI sounds muted" : "UI sounds on")),
                };
                soundTitleButtons.Add(window, sound);
            }
            sound.Icon = plugin.Configuration.UiLcarsSoundsMuted ? FontAwesomeIcon.VolumeMute : FontAwesomeIcon.VolumeUp;
            if (LcarsActive && !window.TitleBarButtons.Contains(sound)) window.TitleBarButtons.Add(sound);
            else if (!LcarsActive) window.TitleBarButtons.Remove(sound);
        }
    }

    private void DrawTitleBarColour()
    {
        using var controls = MaterialControls.Push(HfhPresentation.Controls());
        if (DrawColourEditor("appearance")) plugin.SaveConfig();
    }

    private void BrowseImage()
    {
        imagePicker.OpenFileDialog(UiText.T("Choose background image") + "###HelloFellowHumanBackgroundImagePicker",
    UiText.T("Images") + "{.png,.jpg,.jpeg,.bmp,.gif,.webp,.tif,.tiff,.dds,.tga},.*", (accepted, path) =>
    {
        backgroundImagePickerOpen = false;
        if (!accepted) return;
        var previous = plugin.Configuration.UiColors?.GlassImagePath;
        plugin.Configuration.UiColors = colorDraft = colorDraft with { GlassImagePath = path };
        if (path != previous) plugin.SaveConfig();
    });
        backgroundImagePickerOpen = true;
    }

    private void DrawScreenshotPause(string id)
    {
        var paused = backgroundGlass?.ScreenshotsPaused == true;
        if (!paused && colorDraft.Mode == MaterialColorMode.Glassmorphism && colorDraft.GlassBackground == MaterialGlassBackground.Image)
        { UiGui.TextWrapped("Image backgrounds remain visible to screenshots."); return; }
        ImGui.PushID(id);
        ImGui.BeginDisabled(!paused && backgroundGlass?.CanPauseForScreenshots != true);
        try
        {
            if (MaterialSelection.Checkbox("##pause-backdrop", UiText.T("Pause backdrop for screenshots"), ref paused,
                Math.Max(1, ImGui.GetContentRegionAvail().X))) backgroundGlass?.TrySetScreenshotsPaused(paused);
        }
        finally { ImGui.EndDisabled(); ImGui.PopID(); }
    }

    private void DrawTransparencySettings()
    {
        DrawScreenshotPause("transparency");
        var config = plugin.Configuration;
        var changed = false;
        var enabled = config.UiTransparencyEnabled;
        if (UiGui.Checkbox("Transparency###window-transparency", ref enabled))
        { config.UiTransparencyEnabled = enabled; changed = true; }
        ImGui.BeginDisabled(!config.UiTransparencyEnabled);
        try
        {
        ImGui.SetNextItemWidth(96 * AethertekUI.MaterialTheme.Metrics.Scale);
        var normal = config.UiWindowOpacityPercent;
        if (UiGui.InputInt("Opacity (%)###window-opacity", ref normal, 1, 100))
        { config.UiWindowOpacityPercent = normal; changed = true; }
        var autoFade = config.UiAutoFade;
        if (UiGui.Checkbox("Auto-fade when unfocused###window-auto-fade", ref autoFade))
        { config.UiAutoFade = autoFade; changed = true; }
        ImGui.BeginDisabled(!config.UiAutoFade);
        try
        {
        ImGui.SetNextItemWidth(96 * AethertekUI.MaterialTheme.Metrics.Scale);
        var faded = config.UiFadedOpacityPercent;
        if (UiGui.InputInt("Unfocused opacity (%)###window-faded-opacity", ref faded, 1, 100))
        { config.UiFadedOpacityPercent = faded; changed = true; }
        ImGui.SetNextItemWidth(96 * AethertekUI.MaterialTheme.Metrics.Scale);
        var delay = config.UiUnfocusedDelaySeconds;
        if (UiGui.InputInt("Unfocused delay (seconds)###window-unfocused-delay", ref delay, 1, 100))
        { config.UiUnfocusedDelaySeconds = delay; changed = true; }
        }
        finally { ImGui.EndDisabled(); }
        }
        finally { ImGui.EndDisabled(); }
        if (changed) plugin.SaveConfig();
    }
}
