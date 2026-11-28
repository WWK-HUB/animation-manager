using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace AnimationManager;

public partial class Dashboard : Window
{
    readonly Library library;
    readonly Controller controller;
    readonly DispatcherTimer saveTimer;
    readonly Dictionary<string, TextBlock> states = new();
    readonly Dictionary<string, Task<string>> pendingCovers = new(StringComparer.OrdinalIgnoreCase);
    static readonly Brush CoverFill = new SolidColorBrush(Color.FromRgb(31, 56, 65));
    Profile selected, original;
    AnimationSet selectedAnimation, originalAnimation, reuseSource;
    bool libraryPage, loading, editing, removing, movieLoop;
    string currentFolder;
    int browseVersion;
    public bool AllowClose { get; set; }
    public bool IsBusy { get; private set; }

    enum Field { App, Intro, Loop }
    record PickRow(string Path, string Label, string Detail, bool Folder, VisibleApp Window = null);
    Field field;
    static readonly string[] videoTypes = [".mp4", ".mov", ".m4v", ".webm", ".mkv", ".avi", ".wmv"];

    internal Dashboard(Library library, Controller controller)
    {
        this.library = library;
        this.controller = controller;
        InitializeComponent();
        saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        saveTimer.Tick += (_, _) => Flush();
        this.controller.Changed += UpdateStates;
        if (library.Profiles.Count == 0 && library.Animations.Count > 0)
            LoadAnimations(library.Animations[0]);
        else
            LoadList(library.Profiles.FirstOrDefault());
        UpdateStates();
        if (library.Paused) Footer.Text = "已暂停全部动画";
    }

    public void Open()
    {
        if (!IsVisible) Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }

    void LoadList(Profile select)
    {
        libraryPage = false;
        loading = true;
        states.Clear();
        ProfileList.Items.Clear();
        foreach (var profile in library.Profiles)
        {
            var column = new StackPanel();
            column.Children.Add(new TextBlock
            {
                Text = profile.Name, FontWeight = FontWeights.SemiBold, FontSize = 15,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            var state = new TextBlock
            {
                FontSize = 12, Margin = new Thickness(0, 2, 0, 0), Foreground = (Brush)FindResource("Muted")
            };
            states[profile.Id] = state;
            column.Children.Add(state);
            var item = new ListBoxItem { Tag = profile, Content = column };
            System.Windows.Automation.AutomationProperties.SetName(item, profile.Name);
            ProfileList.Items.Add(item);
            if (select == profile) ProfileList.SelectedItem = item;
        }
        loading = false;
        ShowDetails(select);
        UpdateStates();
    }

    void LoadAnimations(AnimationSet select)
    {
        libraryPage = true;
        loading = true;
        states.Clear();
        ProfileList.Items.Clear();
        foreach (var animation in library.Animations)
        {
            var column = new StackPanel();
            column.Children.Add(new TextBlock
            {
                Text = animation.Name, FontWeight = FontWeights.SemiBold, FontSize = 15,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            column.Children.Add(new TextBlock
            {
                FontSize = 12, Text = animation.HasLoop ? "开场 + 循环" : "仅开场",
                Margin = new Thickness(0, 2, 0, 0), Foreground = (Brush)FindResource("Muted")
            });
            var cover = new Border
            {
                Width = 67, Height = 42, CornerRadius = new CornerRadius(7), Background = CoverFill,
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 9, 0)
            };
            var itemContent = new DockPanel { LastChildFill = true };
            DockPanel.SetDock(cover, Dock.Left);
            itemContent.Children.Add(cover);
            itemContent.Children.Add(column);
            var item = new ListBoxItem { Tag = animation, Content = itemContent };
            System.Windows.Automation.AutomationProperties.SetName(item, animation.Name);
            _ = SetCover(cover, animation, 168);
            ProfileList.Items.Add(item);
            if (select == animation) ProfileList.SelectedItem = item;
        }
        loading = false;
        ShowAnimation(select);
        UpdateStates();
    }

    async Task SetCover(Border view, AnimationSet animation, int width, TextBlock status = null)
    {
        var request = new object();
        view.Tag = request;
        view.Background = CoverFill;
        if (status != null)
        {
            status.Visibility = Visibility.Visible;
            status.Text = animation.HasLoop ? "正在加载循环封面…" : "无循环封面";
        }
        if (!animation.HasLoop) return;
        try
        {
            if (!pendingCovers.TryGetValue(animation.Assets, out var task))
                pendingCovers[animation.Assets] = task = MediaImport.EnsureLoopCover(animation.Assets);
            string path;
            try { path = await task; }
            finally { if (pendingCovers.GetValueOrDefault(animation.Assets) == task) pendingCovers.Remove(animation.Assets); }
            if (view.Tag != request || path == null) return;

            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
            image.DecodePixelWidth = width;
            image.UriSource = new Uri(path);
            image.EndInit();
            image.Freeze();
            view.Background = new ImageBrush(image) { Stretch = status == null ? Stretch.UniformToFill : Stretch.Uniform };
            if (status != null) status.Visibility = Visibility.Collapsed;
        }
        catch (Exception ex)
        {
            if (view.Tag == request && status != null) status.Text = "循环封面暂不可用";
            Log.W("循环封面加载失败 " + ex.Message);
        }
    }

    void SetEditing(bool working)
    {
        editing = working;
        ProfileList.IsEnabled = ProgramTab.IsEnabled = LibraryTab.IsEnabled = AddAnimationButton.IsEnabled = !working;
    }

    void UpdateNav()
    {
        var active = (Brush)new BrushConverter().ConvertFromString("#498CDBCD");
        var normal = (Brush)new BrushConverter().ConvertFromString("#22BED7DB");
        ProgramTab.Background = libraryPage ? normal : active;
        LibraryTab.Background = libraryPage ? active : normal;
        AddAnimationButton.Visibility = libraryPage ? Visibility.Visible : Visibility.Collapsed;
    }

    void ShowEmpty()
    {
        EmptyTitle.Text = libraryPage ? "动画库还没有素材" : "还没有应用到程序的动画";
        EmptyDescription.Text = libraryPage ? "添加一段开场视频，也可以为它搭配循环。" : "在动画库选一套动画，就能应用到已打开的窗口。";
        EmptyLibraryAction.Visibility = libraryPage ? Visibility.Collapsed : Visibility.Visible;
        ShowPane(Empty);
    }

    void ProgramsClicked(object sender, RoutedEventArgs e)
    {
        if (!editing && !libraryPage) return;
        if (!editing) LoadList(library.Profiles.Contains(selected) ? selected : library.Profiles.FirstOrDefault());
    }

    void LibraryClicked(object sender, RoutedEventArgs e)
    {
        if (!editing) LoadAnimations(library.Animations.Contains(selectedAnimation) ? selectedAnimation : library.Animations.FirstOrDefault());
    }

    void OpenAssignedClicked(object sender, RoutedEventArgs e)
    {
        if (selected == null) return;
        LoadAnimations(library.FindAnimation(selected) ?? library.Animations.FirstOrDefault());
    }

    void ShowAnimation(AnimationSet animation)
    {
        selectedAnimation = animation;
        reuseSource = null;
        SetEditing(false);
        CloseClip();
        UpdateNav();
        if (animation == null) { ShowEmpty(); return; }
        AnimationTitle.Text = animation.Name;
        AnimationSummary.Text = animation.HasLoop ? "开场 + 循环" : "仅开场";
        AnimationIntroInfo.Text = animation.HasIntro ? $"{animation.IntroLength:0.##} 秒" : "素材缺失";
        AnimationLoopInfo.Text = animation.HasLoop ? "开场过后重复播放" : "未添加循环素材";
        var bound = library.Profiles.Where(p => p.AnimationId == animation.Id).Select(p => p.Name).ToArray();
        AnimationBindings.Text = bound.Length == 0 ? "尚未应用" : string.Join("、", bound);
        ShowSource(animation.Source);
        ReuseButton.IsEnabled = LibraryIntroPreview.IsEnabled = animation.HasIntro;
        LibraryLoopPreview.IsEnabled = animation.HasLoop;
        _ = SetCover(AnimationCover, animation, 640, CoverStatus);
        ShowPane(AnimationDetails);
    }

    void ShowSource(AnimationSource source)
    {
        SourcePanel.Visibility = source == null ? Visibility.Collapsed : Visibility.Visible;
        SourceLink.NavigateUri = null;
        LicenseLink.NavigateUri = null;
        if (source == null) return;
        SourceCredit.Text = "分镜、动作与剪辑由 " + source.Author + " 设计" + (source.LocalChanges ? " · 本地素材有改动" : "");
        if (Uri.TryCreate(source.ProjectUrl, UriKind.Absolute, out var project)) SourceLink.NavigateUri = project;
        if (Uri.TryCreate(source.LicenseUrl, UriKind.Absolute, out var license)) LicenseLink.NavigateUri = license;
        SourceLink.ToolTip = source.ProjectUrl;
        LicenseLink.ToolTip = source.LicenseUrl;
        LicenseTitle.Text = source.LicenseName;
        SourceRights.Text = source.RightsNote;
    }

    void OpenSourceLink(object sender, System.Windows.Navigation.RequestNavigateEventArgs e)
    {
        e.Handled = true;
        if (e.Uri?.Scheme != Uri.UriSchemeHttps ||
            !string.Equals(e.Uri.Host, "github.com", StringComparison.OrdinalIgnoreCase)) return;
        try { Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true }); }
        catch (Win32Exception) { Footer.Text = "无法打开链接，可在悬停提示中查看地址。"; }
    }

    void ReturnToPage()
    {
        if (libraryPage) ShowAnimation(selectedAnimation);
        else ShowDetails(selected);
    }

    void UpdateStates()
    {
        foreach (Profile profile in library.Profiles)
            if (states.TryGetValue(profile.Id, out var state))
            {
                string next = controller.Status(profile);
                if (state.Text != next) state.Text = next;
            }
        if (selected != null && states.TryGetValue(selected.Id, out var s) && ProfileState.Text != s.Text)
            ProfileState.Text = s.Text;
        PauseButton.Content = library.Paused ? "继续全部" : "暂停全部";
        CountLabel.Text = libraryPage ? $"{library.Animations.Count} 套动画" : $"{library.Profiles.Count} 个程序";
        StatusDot.Fill = (Brush)FindResource(library.Paused ? "Muted" : "Accent");
    }

    void ShowPane(FrameworkElement pane)
    {
        foreach (FrameworkElement element in new FrameworkElement[] { Details, Empty, AnimationDetails, Editor, Picker })
            element.Visibility = element == pane ? Visibility.Visible : Visibility.Collapsed;
        if (SystemParameters.ClientAreaAnimation)
            pane.BeginAnimation(OpacityProperty, new DoubleAnimation(.7, 1, TimeSpan.FromMilliseconds(125))
            { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } });
    }

    void ShowDetails(Profile p)
    {
        selected = p;
        reuseSource = null;
        SetEditing(false);
        CloseClip();
        UpdateNav();
        if (p == null) { ShowEmpty(); return; }
        loading = true;
        ProfileTitle.Text = p.Name;
        ProfileState.Text = controller.Status(p);
        IntroEnabled.IsEnabled = p.HasIntro;
        IntroEnabled.IsChecked = p.Playback.PlayIntro;
        LoopEnabled.IsEnabled = p.HasLoop;
        LoopEnabled.IsChecked = p.Playback.LoopBackground && p.HasLoop;
        LoopPreview.IsEnabled = p.HasLoop;
        Alpha.IsEnabled = p.HasLoop;
        Volume.Value = p.Playback.IntroVolume * 100;
        Alpha.Value = p.Playback.ResidualAlpha * 100;
        Fade.Maximum = Math.Max(.1, p.IntroLength > 0 ? p.IntroLength : p.Playback.FadeStartSeconds);
        Fade.Value = p.Playback.FadeStartSeconds;
        FadeDuration.Value = p.Playback.FadeDurationSeconds;
        MediaSummary.Text = p.HasIntro ? (library.FindAnimation(p)?.Name ?? "已关联动画") : "找不到开屏视频";
        TargetSummary.Text = p.TargetLabel;
        TargetSummary.ToolTip = p.TargetLabel;
        loading = false;
        UpdateSliderText();
        ShowPane(Details);
    }

    void ProfileSelected(object sender, SelectionChangedEventArgs e)
    {
        if (loading || editing || ProfileList.SelectedItem is not ListBoxItem item) return;
        if (item.Tag is Profile profile) ShowDetails(profile);
        else if (item.Tag is AnimationSet animation) ShowAnimation(animation);
    }

    void UpdateSliderText()
    {
        VolumeLabel.Text = $"{Volume.Value:0.#}%";
        AlphaLabel.Text = $"{Alpha.Value:0.#}%";
        FadeLabel.Text = $"{Fade.Value:0.##} 秒";
        DurationLabel.Text = $"{FadeDuration.Value:0.##} 秒";
    }

    void SliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (loading || selected == null) return;
        var options = selected.Playback;
        string changed = ((Slider)sender).Name;
        if (changed == "Volume") options.IntroVolume = Volume.Value / 100;
        if (changed == "Alpha") options.ResidualAlpha = Alpha.Value / 100;
        if (changed == "Fade") options.FadeStartSeconds = Fade.Value;
        if (changed == "FadeDuration") options.FadeDurationSeconds = FadeDuration.Value;
        UpdateSliderText();
        StoreLater();
    }

    void PlaybackChanged(object sender, RoutedEventArgs e)
    {
        if (selected == null) return;
        selected.Playback.PlayIntro = IntroEnabled.IsChecked == true;
        selected.Playback.LoopBackground = LoopEnabled.IsChecked == true;
        StoreLater();
    }

    void StoreLater()
    {
        controller.Apply(selected);
        saveTimer.Stop();
        saveTimer.Start();
    }

    public void Flush()
    {
        if (!saveTimer.IsEnabled) return;
        saveTimer.Stop();
        SaveSettings();
    }

    void SaveSettings()
    {
        try { library.Save(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Footer.Text = "保存失败。请检查动画库目录的写入权限。";
            Log.W(ex.ToString());
        }
    }

    public void TogglePause()
    {
        library.Paused = !library.Paused;
        if (library.Paused) controller.StopAll();
        else controller.ResumeLoops();
        SaveSettings();
        Footer.Text = library.Paused ? "已暂停全部动画" : "后台监听开启";
        UpdateStates();
    }

    void PauseClicked(object sender, RoutedEventArgs e) => TogglePause();

    void Preview(bool intro)
    {
        if (selected == null) return;
        string error = controller.Preview(selected, intro);
        Footer.Text = error ?? $"正在 {selected.Name} 窗口播放预览";
    }
    void PreviewIntroClicked(object sender, RoutedEventArgs e) => Preview(true);
    void PreviewLoopClicked(object sender, RoutedEventArgs e) => Preview(false);
    void StopClicked(object sender, RoutedEventArgs e)
    {
        if (selected != null) controller.Stop(selected);
        Footer.Text = library.Paused ? "已暂停全部动画" : "已停止当前动画";
    }

    void BeginEdit(Profile profile, AnimationSet animation)
    {
        if (editing || IsBusy) return;
        Flush();
        original = profile;
        originalAnimation = animation;
        SetEditing(true);
        removing = false;
        RemoveButton.Content = "移除配置";
        RemoveButton.Visibility = profile == null ? Visibility.Collapsed : Visibility.Visible;
        EditorTitle.Text = libraryPage ? (animation == null ? "添加动画" : "编辑动画") : "编辑程序";
        EditNameLabel.Text = libraryPage ? "动画名称" : "软件名称";
        System.Windows.Automation.AutomationProperties.SetName(EditName, EditNameLabel.Text);
        TargetFields.Visibility = libraryPage ? Visibility.Collapsed : Visibility.Visible;
        VideoFields.Visibility = libraryPage ? Visibility.Visible : Visibility.Collapsed;
        EditLoopLabel.Text = animation == null ? "循环视频（必填）" : "循环视频";
        ClearLoopButton.Visibility = animation == null ? Visibility.Collapsed : Visibility.Visible;
        SaveButton.Content = libraryPage ? "保存动画" : "保存设置";
        EditorHint.Text = "";
        EditName.Text = profile?.Name ?? animation?.Name ?? "";
        EditApp.Text = profile?.TargetLabel ?? "";
        EditIntro.Text = animation?.HasIntro == true ? Path.Combine(animation.Assets, "intro.mp4") : "";
        EditLoop.Text = animation?.HasLoop == true ? Path.Combine(animation.Assets, "loop.mp4") : "";
        AppBrowse.IsEnabled = profile?.AppPath != null;
        ShowPane(Editor);
        Editor.ScrollToTop();
    }

    void AddClicked(object sender, RoutedEventArgs e) => BeginEdit(null, null);
    void EditClicked(object sender, RoutedEventArgs e) => BeginEdit(selected, null);
    void EditAnimationClicked(object sender, RoutedEventArgs e) => BeginEdit(null, selectedAnimation);

    void ReuseClicked(object sender, RoutedEventArgs e)
    {
        if (selectedAnimation == null || editing || IsBusy) return;
        Flush();
        reuseSource = selectedAnimation;
        SetEditing(true);
        OpenPicker(Field.App);
    }

    bool HasTarget(string path, Profile except)
    {
        var name = Path.GetFileNameWithoutExtension(path);
        return library.Profiles.Any(p => p != except &&
            (string.Equals(p.AppPath, path, StringComparison.OrdinalIgnoreCase) ||
             p.AppPath == null && p.ProcessNames.Contains(name, StringComparer.OrdinalIgnoreCase)));
    }

    static string ProgramName(string path)
    {
        string fallback = Path.GetFileNameWithoutExtension(path);
        try
        {
            string description = FileVersionInfo.GetVersionInfo(path).FileDescription?.Trim();
            return string.IsNullOrWhiteSpace(description) ? fallback : description;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Win32Exception)
        {
            return fallback;
        }
    }

    void ReuseFor(VisibleApp chosen)
    {
        var source = reuseSource;
        if (!source.HasIntro || source.Defaults.LoopBackground && !source.HasLoop)
        {
            PickerHint.Text = "这套动画缺少启用的素材，请补齐后再应用。";
            return;
        }
        var current = Targets.Read(true, includeMinimized: true, allWindows: true).FirstOrDefault(w => w.Target == chosen.Target);
        if (current == null)
        {
            PickerHint.Text = "这个窗口已关闭。请刷新窗口列表。";
            return;
        }
        var existing = library.Profiles.FirstOrDefault(p => p.Matches(current));
        if (existing?.AnimationId == source.Id)
        {
            PickerHint.Text = "这个程序已在使用这套动画。";
            return;
        }
        if (current.Path == null && existing == null)
        {
            PickerHint.Text = "无法读取此窗口的程序路径。";
            return;
        }

        var names = library.Profiles.Select(p => p.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        string baseName = existing?.Name ?? ProgramName(current.Path);
        string name = baseName;
        if (existing == null)
            for (int i = 2; names.Contains(name); i++) name = $"{baseName} ({i})";

        var config = existing?.Playback.Copy() ?? source.Defaults.Copy();
        config.FadeStartSeconds = source.Defaults.FadeStartSeconds;
        if (!source.HasLoop) config.LoopBackground = false;
        var profile = new Profile
        {
            Id = existing?.Id ?? Guid.NewGuid().ToString("N"), Name = name,
            AppPath = existing == null ? current.Path : existing.AppPath,
            ProcessNames = existing?.ProcessNames ?? [], Playback = config
        };
        profile.Bind(source);
        try { library.Commit(profile, existing); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            PickerHint.Text = "无法保存新配置，请检查动画库目录的权限。";
            Log.W(ex.ToString());
            return;
        }

        if (existing != null) controller.Stop(existing);
        controller.ApplyToOpenWindow(profile, current.Target);
        selected = profile;
        browseVersion++;
        ShowAnimation(source);
        Footer.Text = $"已将「{source.Name}」应用到 {profile.Name}";
    }

    void CancelEditClicked(object sender, RoutedEventArgs e)
    {
        if (!IsBusy) ReturnToPage();
    }

    void RemoveClicked(object sender, RoutedEventArgs e)
    {
        if (original == null || IsBusy) return;
        if (!removing)
        {
            removing = true;
            RemoveButton.Content = "确认移除";
            EditorHint.Text = "移除后此软件将不再播放动画。";
            return;
        }
        try
        {
            library.Remove(original);
            controller.Stop(original);
            LoadList(library.Profiles.FirstOrDefault());
            Footer.Text = "已移除程序配置";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            EditorHint.Text = "无法保存移除操作，请检查目录权限。";
        }
    }

    void SaveProgram(string name)
    {
        bool legacy = original.AppPath == null;
        string path = legacy ? null : EditApp.Text;
        if (!legacy && (!File.Exists(path) || HasTarget(path, original))
            || library.Profiles.Any(p => p != original && string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)))
        {
            EditorHint.Text = "程序路径不可用，或这个名称已有配置。";
            return;
        }
        var profile = new Profile
        {
            Id = original.Id, AnimationId = original.AnimationId, Name = name, AppPath = path,
            ProcessNames = original.ProcessNames, Assets = original.Assets,
            IntroLength = original.IntroLength, Playback = original.Playback
        };
        library.Commit(profile, original);
        if (path != original.AppPath) { controller.Stop(original); controller.Track(profile); }
        LoadList(profile);
        Footer.Text = $"已保存 {profile.Name}";
    }

    async void SaveEditClicked(object sender, RoutedEventArgs e)
    {
        if (IsBusy) return;
        string name = EditName.Text.Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            EditorHint.Text = libraryPage ? "请填写动画名称。" : "请填写程序名称。";
            return;
        }
        if (!libraryPage)
        {
            try { SaveProgram(name); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            { EditorHint.Text = "无法保存程序设置，请检查目录权限。"; Log.W(ex.ToString()); }
            return;
        }

        if (!TryReadVideoPath(EditIntro, out var intro) ||
            !TryReadVideoPath(EditLoop, out var loop, optional: originalAnimation != null)) return;
        if (library.Animations.Any(a => a != originalAnimation && string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase)))
        {
            EditorHint.Text = "这个动画名称已存在。";
            return;
        }
        IsBusy = true;
        Editor.IsEnabled = false;
        CloseClip();
        EditorHint.Text = "正在检查并准备视频…";
        try
        {
            var old = originalAnimation;
            bool changed = old == null || intro != Path.Combine(old.Assets, "intro.mp4")
                || loop != (old.HasLoop ? Path.Combine(old.Assets, "loop.mp4") : "");
            var media = changed ? await MediaImport.Prepare(library.Root, intro, loop) : (old.Assets, old.IntroLength);
            var options = old?.Defaults.Copy() ?? new Config();
            if (changed) options.FadeStartSeconds = Math.Max(0, media.Item2 - .6);
            options.LoopBackground = loop.Length > 0;
            var animation = new AnimationSet
            {
                Id = old?.Id ?? Guid.NewGuid().ToString("N"), Name = name,
                Assets = media.Item1, IntroLength = media.Item2, Defaults = options,
                Source = changed && old?.Source != null ? old.Source with { LocalChanges = true } : old?.Source
            };
            library.SaveAnimation(animation, old);
            if (changed)
                foreach (var profile in library.Profiles.Where(p => p.AnimationId == animation.Id)) controller.Stop(profile);
            LoadAnimations(animation);
            Footer.Text = $"已保存「{animation.Name}」";
        }
        catch (Exception ex)
        {
            EditorHint.Text = ex is IOException ? ex.Message : "无法准备视频，请检查文件格式或目录权限。";
            Log.W(ex.ToString());
        }
        finally
        {
            IsBusy = false;
            Editor.IsEnabled = true;
        }
    }

    void OpenPicker(Field next)
    {
        field = next;
        CloseClip();
        PickerTitle.Text = reuseSource != null ? "应用到其他程序"
            : next == Field.App ? "选择目标程序" : next == Field.Intro ? "选择开屏视频" : "选择循环视频";
        PickerDescription.Visibility = reuseSource == null ? Visibility.Collapsed : Visibility.Visible;
        PickerDescription.Text = reuseSource == null ? "" : $"选择一个已打开的窗口，将「{reuseSource.Name}」应用到该程序。";
        PickerAddress.Visibility = PickerFolders.Visibility = reuseSource == null ? Visibility.Visible : Visibility.Collapsed;
        PickerChoose.Content = reuseSource == null ? "选择" : "应用";
        PickerChoose.IsEnabled = reuseSource == null;
        RunningButton.Content = reuseSource == null ? "正在运行" : "刷新窗口";
        RunningButton.Visibility = next == Field.App ? Visibility.Visible : Visibility.Collapsed;
        ShowPane(Picker);
        if (next == Field.App) Running();
        else
        {
            string value = (next == Field.Intro ? EditIntro.Text : EditLoop.Text).Trim().Trim('"');
            Navigate(File.Exists(value) ? Path.GetDirectoryName(value) : Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
        }
    }
    void BrowseAppClicked(object sender, RoutedEventArgs e) => OpenPicker(Field.App);
    void BrowseIntroClicked(object sender, RoutedEventArgs e) => OpenPicker(Field.Intro);
    void BrowseLoopClicked(object sender, RoutedEventArgs e) => OpenPicker(Field.Loop);
    void LeavePicker()
    {
        browseVersion++;
        if (reuseSource != null) ReturnToPage();
        else ShowPane(Editor);
    }

    void PickerBackClicked(object sender, RoutedEventArgs e) => LeavePicker();
    void RunningClicked(object sender, RoutedEventArgs e) => Running();
    void DrivesClicked(object sender, RoutedEventArgs e) => Drives();
    void DesktopClicked(object sender, RoutedEventArgs e) => Navigate(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
    void ParentClicked(object sender, RoutedEventArgs e)
    {
        var parent = currentFolder == null ? null : Directory.GetParent(currentFolder);
        if (parent == null) Drives();
        else Navigate(parent.FullName);
    }
    void GoClicked(object sender, RoutedEventArgs e) => Navigate(PickerLocation.Text);
    void LocationKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { Navigate(PickerLocation.Text); e.Handled = true; }
    }
    void ChooseClicked(object sender, RoutedEventArgs e) => PickSelected();
    void PickerDoubleClicked(object sender, MouseButtonEventArgs e)
    {
        if (reuseSource == null) PickSelected();
    }

    void PickerSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (reuseSource == null) return;
        var row = (PickerList.SelectedItem as ListBoxItem)?.Tag as PickRow;
        PickerChoose.IsEnabled = row?.Window != null;
        if (row?.Window == null) return;
        var current = library.Profiles.FirstOrDefault(p => p.Matches(row.Window));
        PickerHint.Text = current == null ? "应用后，此程序下次打开时也会播放。"
            : current.AnimationId == reuseSource.Id ? "此程序已使用这套动画。"
            : $"应用后将更换 {current.Name} 当前关联的动画。";
    }
    void PickerKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { PickSelected(); e.Handled = true; }
    }

    static bool IsVideoFile(string path) => videoTypes.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    static bool IsAccepted(string path, Field target) => target == Field.App
        ? ".exe".Equals(Path.GetExtension(path), StringComparison.OrdinalIgnoreCase) : IsVideoFile(path);

    bool TryReadVideoPath(TextBox input, out string path, bool optional = false, string droppedPath = null)
    {
        path = (droppedPath ?? input.Text).Trim().Trim('"');
        if (path.Length == 0 && optional) return true;

        string label = input == EditIntro ? "开场视频" : "循环视频";
        try
        {
            if (path.Length == 0) throw new IOException("请粘贴完整路径、拖入文件或选择视频。");
            if (path.Contains('%') && (!Path.IsPathFullyQualified(path) || !File.Exists(path)))
                path = Environment.ExpandEnvironmentVariables(path);
            if (!Path.IsPathFullyQualified(path)) throw new IOException("请输入完整的文件路径。");
            path = Path.GetFullPath(path);
            if (!IsVideoFile(path)) throw new IOException("支持 MP4、MOV、M4V、WebM、MKV、AVI 和 WMV。");
            if (!File.Exists(path)) throw new IOException("找不到此视频或无法读取，请检查路径和访问权限。");
            EditorHint.Text = "";
            return true;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
        {
            EditorHint.Text = $"{label} · {(ex is ArgumentException ? "文件路径无效。" : ex.Message)}";
            input.Focus();
            return false;
        }
    }

    static string[] DroppedVideos(DragEventArgs e) => e.Data.GetData(DataFormats.FileDrop, autoConvert: false) as string[];

    void VideoDragOver(object sender, DragEventArgs e)
    {
        var input = (TextBox)sender;
        var files = DroppedVideos(e);
        e.Effects = !IsBusy && files is [var file] && IsVideoFile(file)
            ? e.AllowedEffects & DragDropEffects.Copy : DragDropEffects.None;
        if (e.Effects == DragDropEffects.Copy) input.SetCurrentValue(Control.BorderBrushProperty, FindResource("Accent"));
        else input.ClearValue(Control.BorderBrushProperty);
        e.Handled = true;
    }

    void VideoDragLeave(object sender, DragEventArgs e) => ((TextBox)sender).ClearValue(Control.BorderBrushProperty);

    void VideoDrop(object sender, DragEventArgs e)
    {
        var input = (TextBox)sender;
        input.ClearValue(Control.BorderBrushProperty);
        e.Handled = true;
        e.Effects = DragDropEffects.None;
        if (IsBusy) return;
        if (DroppedVideos(e) is not [var file])
        {
            EditorHint.Text = "请向对应输入框拖入一个视频文件。";
            return;
        }
        if ((e.AllowedEffects & DragDropEffects.Copy) == 0 || !TryReadVideoPath(input, out var path, droppedPath: file)) return;
        input.Text = path;
        input.Focus();
        input.CaretIndex = path.Length;
        e.Effects = DragDropEffects.Copy;
    }

    void VideoPathChanged(object sender, TextChangedEventArgs e)
    {
        if (!editing) return;
        EditorHint.Text = "";
        CloseClip();
    }

    void Running()
    {
        browseVersion++;
        currentFolder = null;
        PickerLocation.Text = "";
        var available = Targets.Read(true, includeMinimized: reuseSource != null, allWindows: reuseSource != null)
            .Where(w => w.Path != null || reuseSource != null && library.Profiles.Any(p => p.Matches(w)));
        if (reuseSource == null)
        {
            SetRows(available.DistinctBy(w => w.Path, StringComparer.OrdinalIgnoreCase)
                .Select(w => new PickRow(w.Path, w.ProcessName, w.Title, false)));
            PickerHint.Text = "也可以浏览磁盘，或在上方粘贴程序的完整路径。";
            return;
        }
        var rows = available.Select(w =>
        {
            string note = w.ProcessName;
            var profile = library.Profiles.FirstOrDefault(p => p.Matches(w));
            if (profile != null) note += " · 已配置";
            if (Native.IsIconic(w.Target.Hwnd)) note += " · 已最小化";
            return new PickRow(w.Path, w.Title, note, false, w);
        }).ToArray();
        SetRows(rows);
        PickerHint.Text = rows.Length == 0 ? "暂未找到可用窗口。打开目标程序后，点刷新窗口。" : "请选择要应用这套动画的窗口。";
    }

    void Drives()
    {
        browseVersion++;
        currentFolder = null;
        PickerLocation.Text = "";
        SetRows(Directory.GetLogicalDrives().Select(d => new PickRow(d, d, "磁盘", true)));
        PickerHint.Text = "";
    }

    async void Navigate(string path)
    {
        int version = ++browseVersion;
        try
        {
            path = Environment.ExpandEnvironmentVariables(path.Trim().Trim('"'));
            if (!Path.IsPathFullyQualified(path)) throw new IOException();
            path = Path.GetFullPath(path);
            if (File.Exists(path) && IsAccepted(path, field)) { UseFile(path); return; }
            PickerHint.Text = "正在读取文件夹…";
            PickerList.Items.Clear();
            var allowedField = field;
            var rows = await Task.Run(() =>
            {
                var directories = Directory.EnumerateDirectories(path)
                    .Select(p => new PickRow(p, Path.GetFileName(p), "文件夹", true)).OrderBy(p => p.Label, StringComparer.CurrentCultureIgnoreCase);
                var files = Directory.EnumerateFiles(path).Where(p => IsAccepted(p, allowedField))
                    .Select(p => new PickRow(p, Path.GetFileName(p), "", false)).OrderBy(p => p.Label, StringComparer.CurrentCultureIgnoreCase);
                return directories.Concat(files).ToArray();
            });
            if (version != browseVersion) return;
            PickerLocation.Text = currentFolder = path;
            SetRows(rows);
            PickerHint.Text = rows.Length == 0 ? "这个文件夹里没有可选文件。" : "";
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException)
        {
            if (version == browseVersion) PickerHint.Text = "无法打开此路径。请检查位置、文件类型或访问权限。";
        }
    }

    void SetRows(IEnumerable<PickRow> rows)
    {
        PickerList.Items.Clear();
        foreach (var row in rows)
        {
            var item = new DockPanel();
            if (row.Detail.Length > 0)
            {
                var hint = new TextBlock
                {
                    Text = row.Detail, Foreground = (Brush)FindResource("Muted"), FontSize = 12,
                    MaxWidth = 215, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(12, 0, 0, 0)
                };
                DockPanel.SetDock(hint, Dock.Right);
                item.Children.Add(hint);
            }
            item.Children.Add(new TextBlock { Text = row.Label, TextTrimming = TextTrimming.CharacterEllipsis });
            var box = new ListBoxItem { Content = item, Tag = row, ToolTip = row.Path };
            System.Windows.Automation.AutomationProperties.SetName(box, row.Label);
            PickerList.Items.Add(box);
        }
    }

    void PickSelected()
    {
        if (PickerList.SelectedItem is not ListBoxItem item || item.Tag is not PickRow row) return;
        if (reuseSource != null) { if (row.Window != null) ReuseFor(row.Window); return; }
        if (row.Folder) Navigate(row.Path);
        else UseFile(row.Path);
    }

    void UseFile(string path)
    {
        if (!File.Exists(path) || !IsAccepted(path, field))
        {
            PickerHint.Text = "该文件不可用，或类型与当前选项不符。";
            return;
        }
        browseVersion++;
        if (field == Field.App)
        {
            EditApp.Text = path;
            if (string.IsNullOrWhiteSpace(EditName.Text)) EditName.Text = ProgramName(path);
        }
        else if (field == Field.Intro) EditIntro.Text = path;
        else EditLoop.Text = path;
        EditorHint.Text = "";
        ShowPane(Editor);
    }

    void ClearLoopClicked(object sender, RoutedEventArgs e) => EditLoop.Clear();
    void TestIntroClicked(object sender, RoutedEventArgs e) { if (TryReadVideoPath(EditIntro, out var path)) ShowClip(path, false); }
    void TestLoopClicked(object sender, RoutedEventArgs e) { if (TryReadVideoPath(EditLoop, out var path)) ShowClip(path, true); }
    void LibraryIntroClicked(object sender, RoutedEventArgs e) => ShowClip(Path.Combine(selectedAnimation.Assets, "intro.mp4"), false);
    void LibraryLoopClicked(object sender, RoutedEventArgs e) => ShowClip(Path.Combine(selectedAnimation.Assets, "loop.mp4"), true);

    void ShowClip(string file, bool loop)
    {
        if (!File.Exists(file))
        {
            EditorHint.Text = "请先选择要预览的视频。";
            return;
        }
        CloseClip();
        movieLoop = loop;
        bool fromLibrary = AnimationDetails.Visibility == Visibility.Visible;
        var preview = fromLibrary ? LibraryPreview : InlinePreview;
        var player = fromLibrary ? LibraryClip : ClipPlayer;
        var label = fromLibrary ? LibraryClipLabel : ClipLabel;
        preview.Visibility = Visibility.Visible;
        label.Text = loop ? "循环素材预览" : "开场素材预览";
        player.IsMuted = loop;
        player.Volume = selectedAnimation?.Defaults.IntroVolume ?? .65;
        player.Source = new Uri(file);
        player.Play();
        Dispatcher.BeginInvoke(() => preview.BringIntoView(), DispatcherPriority.Loaded);
    }
    void ClipEnded(object sender, RoutedEventArgs e)
    {
        if (movieLoop && sender is MediaElement player) { player.Position = TimeSpan.Zero; player.Play(); }
    }
    void ClipFailed(object sender, ExceptionRoutedEventArgs e)
    {
        (sender == LibraryClip ? LibraryClipLabel : ClipLabel).Text = "系统无法预览此视频。";
        Log.W(e.ErrorException?.Message ?? "素材预览失败");
    }
    void CloseClipClicked(object sender, RoutedEventArgs e) => CloseClip();
    void CloseClip()
    {
        if (ClipPlayer == null) return;
        foreach (var player in new[] { ClipPlayer, LibraryClip })
        {
            if (player?.Source == null) continue;
            player.Stop();
            player.Close();
            player.Source = null;
        }
        InlinePreview.Visibility = LibraryPreview.Visibility = Visibility.Collapsed;
    }

    void MinimizeClicked(object sender, RoutedEventArgs e) { CloseClip(); WindowState = WindowState.Minimized; }
    void HideClicked(object sender, RoutedEventArgs e) { Flush(); CloseClip(); Hide(); }
    void DragTitle(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left && e.LeftButton == MouseButtonState.Pressed)
        {
            try { DragMove(); }
            catch (InvalidOperationException) { }
        }
    }
    protected override void OnClosing(CancelEventArgs e)
    {
        Flush();
        CloseClip();
        if (!AllowClose) { e.Cancel = true; Hide(); }
        base.OnClosing(e);
    }
    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape && !IsBusy)
        {
            if (Picker.Visibility == Visibility.Visible) LeavePicker();
            else if (editing) ReturnToPage();
            else Hide();
            e.Handled = true;
        }
        base.OnPreviewKeyDown(e);
    }
}
