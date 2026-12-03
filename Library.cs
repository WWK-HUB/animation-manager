using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;

namespace AnimationManager;

public sealed class Subtitle
{
    public string Text = "";
    public double Start;
    public double End;
}

public sealed class Config
{
    public bool PlayIntro = true;
    public bool LoopBackground = true;
    public double FadeStartSeconds = 8;
    public double FadeDurationSeconds = 1.2;
    public double ResidualAlpha = .28;
    public double IntroVolume = .65;
    public bool ShowSubtitles;
    public double SubtitleFadeSeconds = .5;
    public double SubtitleWidthRatio = .6;
    public List<Subtitle> Subtitles = new();

    public Config Copy()
    {
        var copy = (Config)MemberwiseClone();
        copy.Subtitles = Subtitles.Select(s => new Subtitle { Text = s.Text, Start = s.Start, End = s.End }).ToList();
        return copy;
    }
}

public sealed record AnimationSource(string Author, string ProjectUrl, string LicenseUrl, string LicenseName, string RightsNote, bool LocalChanges = false);

public sealed class AnimationSet
{
    public string Id { get; set; }
    public string Name { get; set; }
    public string Assets { get; set; }
    public double IntroLength { get; set; }
    public Config Defaults { get; set; } = new();
    public AnimationSource Source { get; set; }

    [JsonIgnore] public bool HasIntro => File.Exists(Path.Combine(Assets, "intro.mp4"));
    [JsonIgnore] public bool HasLoop => File.Exists(Path.Combine(Assets, "loop.mp4"));
}

public sealed class Profile
{
    public string Id { get; set; }
    public string Name { get; set; }
    public string AppPath { get; set; }
    public string[] ProcessNames { get; set; } = [];
    public string AnimationId { get; set; }
    public string Assets { get; set; }
    public Config Playback { get; set; } = new();
    public double IntroLength { get; set; }

    public void Bind(AnimationSet animation)
    {
        AnimationId = animation.Id;
        Assets = animation.Assets;
        IntroLength = animation.IntroLength;
    }

    [JsonIgnore] public string TargetLabel => AppPath ?? string.Join(" / ", ProcessNames);
    [JsonIgnore] public bool HasIntro => File.Exists(Path.Combine(Assets, "intro.mp4"));
    [JsonIgnore] public bool HasLoop => File.Exists(Path.Combine(Assets, "loop.mp4"));
    public bool Matches(VisibleApp app) => AppPath == null
        ? ProcessNames.Contains(app.ProcessName, StringComparer.OrdinalIgnoreCase)
        : string.Equals(AppPath, app.Path, StringComparison.OrdinalIgnoreCase);
}

public sealed class Library
{
    const string ProjectUrl = "https://github.com/WWK-HUB/animation-manager";
    const string UpstreamUrl = "https://github.com/wynneceles/ai-boot-animations";
    public string Root { get; }
    public List<Profile> Profiles { get; private set; } = new();
    public List<AnimationSet> Animations { get; private set; } = new();
    public bool Paused { get; set; }

    sealed class Document
    {
        public bool Paused { get; set; }
        public List<Profile> Profiles { get; set; } = new();
        public List<AnimationSet> Animations { get; set; } = new();
    }

    static readonly JsonSerializerOptions Json = new()
    {
        IncludeFields = true,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true
    };

    public Library(string root, bool migrateLegacy = true)
    {
        Root = root;
        Directory.CreateDirectory(Root);
        string file = Path.Combine(Root, "library.json");
        bool changed;
        if (File.Exists(file))
        {
            var document = JsonSerializer.Deserialize<Document>(File.ReadAllText(file), Json)
                ?? throw new IOException("动画库格式无效。");
            Profiles = document.Profiles;
            Animations = document.Animations ?? new();
            Paused = document.Paused;
            changed = LinkAnimationSets();
        }
        else
        {
            if (migrateLegacy)
            {
                ImportLegacy("dsh", "DeepSeek Harness", "DSHBootAnimation", ["DeepSeek Harness"], 12.966667);
                ImportLegacy("gpt", "ChatGPT / Codex", "GPTBootAnimation", ["ChatGPT", "Codex"], 17.933333);
            }
            LinkAnimationSets();
            AddOriginal("dsh", "DeepSeek Harness · 深海鲸语", 12.966667, 12.3, .383, .665);
            AddOriginal("gpt", "ChatGPT / Codex · 星海龙娘", 17.933333, 17.12, .321, .335);
            changed = true;
        }
        if (AddUpstream("claude", "Claude 原版", "v1.2.6", 22.333333, 10.767)) changed = true;
        if (AddUpstream("codex", "ChatGPT / Codex 原版", "gpt-v1.2.5", 20.3, 11.4)) changed = true;
        if (AddUpstream("antigravity", "Antigravity 原版", "gemini-v1.1.0", 25.266667, 12.93)) changed = true;
        if (changed) Save();
    }

    bool LinkAnimationSets()
    {
        bool changed = false;
        foreach (var profile in Profiles)
        {
            var animation = FindAnimation(profile);
            if (animation == null)
            {
                animation = Animations.FirstOrDefault(a => string.Equals(a.Assets, profile.Assets, StringComparison.OrdinalIgnoreCase));
                if (animation == null)
                {
                    animation = new AnimationSet
                    {
                        Id = Guid.NewGuid().ToString("N"), Name = profile.Name,
                        Assets = profile.Assets, IntroLength = profile.IntroLength, Defaults = profile.Playback.Copy()
                    };
                    Animations.Add(animation);
                }
                changed = true;
            }
            profile.Bind(animation);
        }
        return changed;
    }

    public AnimationSet FindAnimation(Profile profile) => Animations.FirstOrDefault(a => a.Id == profile.AnimationId);

    public void SaveAnimation(AnimationSet animation, AnimationSet existing)
    {
        int index = existing == null ? -1 : Animations.IndexOf(existing);
        if (index < 0) Animations.Add(animation);
        else Animations[index] = animation;
        var bindings = Profiles.Where(p => p.AnimationId == animation.Id)
            .Select(p => (Profile: p, Options: p.Playback.Copy())).ToArray();
        foreach (var binding in bindings)
        {
            var p = binding.Profile;
            p.Bind(animation);
            p.Playback.FadeStartSeconds = Math.Min(p.Playback.FadeStartSeconds, Math.Max(0, animation.IntroLength - .04));
            if (!animation.HasLoop) p.Playback.LoopBackground = false;
        }
        try { Save(); }
        catch
        {
            if (index < 0) Animations.Remove(animation);
            else
            {
                Animations[index] = existing;
                foreach (var binding in bindings)
                {
                    binding.Profile.Bind(existing);
                    binding.Profile.Playback = binding.Options;
                }
            }
            throw;
        }
    }

    void ImportLegacy(string id, string name, string folder, string[] names, double duration)
    {
        string source = Path.Combine(@"D:\AIBootAnimations", folder, "assets");
        if (!File.Exists(Path.Combine(source, "intro.mp4"))) return;
        string destination = Path.Combine(Root, "media", id);
        Directory.CreateDirectory(destination);
        foreach (string file in Directory.EnumerateFiles(source))
            File.Copy(file, Path.Combine(destination, Path.GetFileName(file)), true);

        string legacySettings = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), folder, "config.json");
        var settings = File.Exists(legacySettings)
            ? JsonSerializer.Deserialize<Config>(File.ReadAllText(legacySettings), Json) ?? new Config()
            : new Config();
        Profiles.Add(new Profile { Id = id, Name = name, ProcessNames = names, Assets = destination, Playback = settings, IntroLength = duration });
    }

    void AddOriginal(string slug, string name, double duration, double fadeStart, double alpha, double volume)
    {
        var attribution = new AnimationSource("WWK-HUB", ProjectUrl, ProjectUrl + "/blob/main/LICENSE-ANIMATIONS.md",
            "素材许可 CC BY-NC 4.0", "原创动画。仅限非商业使用，须署名并保留来源。涉及第三方要素的权利由相应权利人保留。");
        AddBundledAnimation("original-" + slug, Path.Combine("originals", slug), name, duration,
            new Config { FadeStartSeconds = fadeStart, ResidualAlpha = alpha, IntroVolume = volume }, attribution);
    }

    bool AddUpstream(string slug, string name, string version, double duration, double fadeStart)
    {
        var attribution = new AnimationSource("wynneceles", UpstreamUrl + "/releases/tag/" + version,
            UpstreamUrl + $"/blob/{version}/{slug}/assets/LICENSE.md", "素材许可 CC BY-NC-ND 4.0",
            "上游原版。作者有权授权的部分须署名、仅限非商业使用，改编版不得分发。角色形象权利归原设计者。");
        return AddBundledAnimation("upstream-" + slug, Path.Combine("upstream", slug), name, duration,
            new Config { FadeStartSeconds = fadeStart, ResidualAlpha = .25, IntroVolume = 1 }, attribution);
    }

    bool AddBundledAnimation(string id, string assetFolder, string name, double duration, Config defaults, AnimationSource attribution)
    {
        if (Animations.Any(animation => animation.Id == id)) return false;
        string source = Path.Combine(AppContext.BaseDirectory, "assets", assetFolder);
        if (!File.Exists(Path.Combine(source, "intro.mp4")) || !File.Exists(Path.Combine(source, "loop.mp4"))) return false;

        string destination = Path.Combine(Root, "media", id);
        Directory.CreateDirectory(destination);
        var writeTime = DateTime.UtcNow;
        foreach (string file in Directory.EnumerateFiles(source))
        {
            string target = Path.Combine(destination, Path.GetFileName(file));
            File.Copy(file, target, true);
            File.SetLastWriteTimeUtc(target, writeTime);
        }

        Animations.Add(new AnimationSet
        {
            Id = id, Name = name, Assets = destination, IntroLength = duration,
            Defaults = defaults, Source = attribution
        });
        return true;
    }

    public void Save()
    {
        string target = Path.Combine(Root, "library.json");
        string stage = target + ".tmp";
        File.WriteAllText(stage, JsonSerializer.Serialize(new Document { Profiles = Profiles, Animations = Animations, Paused = Paused }, Json));
        File.Move(stage, target, true);
    }

    public void Commit(Profile profile, Profile existing)
    {
        int index = existing == null ? -1 : Profiles.IndexOf(existing);
        if (index < 0) Profiles.Add(profile);
        else Profiles[index] = profile;
        try { Save(); }
        catch
        {
            if (index < 0) Profiles.Remove(profile);
            else Profiles[index] = existing;
            throw;
        }
    }

    public void Remove(Profile profile)
    {
        int index = Profiles.IndexOf(profile);
        if (index < 0) return;
        Profiles.RemoveAt(index);
        try { Save(); }
        catch { Profiles.Insert(index, profile); throw; }
    }
}

static class Log
{
    public static string Pathname { get; set; }
    public static void W(string message)
    {
        try
        {
            if (File.Exists(Pathname) && new FileInfo(Pathname).Length > 1024 * 1024)
                File.Move(Pathname, Pathname + ".old", true);
            File.AppendAllText(Pathname, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} {message}{Environment.NewLine}");
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}

public record VisibleApp(Target Target, string ProcessName, string Path, string Title, long Area);
static class Targets
{
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    public static extern bool SetForegroundWindow(IntPtr handle);

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    struct Placement
    {
        public int Length, Flags, Show;
        public Native.POINT Min, Max;
        public Native.RECT Normal;
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool GetWindowPlacement(IntPtr handle, ref Placement placement);

    public static List<VisibleApp> Read(bool paths, bool includeMinimized = false, bool allWindows = false)
    {
        var windows = new Dictionary<long, VisibleApp>();
        Native.EnumWindows((handle, _) =>
        {
            if (!Native.IsWindowVisible(handle) || Native.Cloaked(handle)
                || Native.GetWindow(handle, Native.GW_OWNER) != IntPtr.Zero
                || Native.GetWindowTextLength(handle) == 0) return true;
            Native.RECT rect;
            if (Native.IsIconic(handle))
            {
                var placement = new Placement { Length = System.Runtime.InteropServices.Marshal.SizeOf<Placement>() };
                if (!includeMinimized || !GetWindowPlacement(handle, ref placement)) return true;
                rect = placement.Normal;
            }
            else if (!Native.Bounds(handle, out rect)) return true;
            int width = rect.Right - rect.Left, height = rect.Bottom - rect.Top;
            if (width < 400 || height < 300) return true;
            Native.GetWindowThreadProcessId(handle, out var pid);
            if (pid == Environment.ProcessId || pid == 0) return true;
            long area = (long)width * height;
            long key = allWindows ? handle.ToInt64() : pid;
            if (windows.TryGetValue(key, out var best) && best.Area >= area) return true;
            try
            {
                using var proc = Process.GetProcessById((int)pid);
                string path = null;
                if (paths)
                {
                    try { path = proc.MainModule?.FileName; }
                    catch (System.ComponentModel.Win32Exception) { }
                }
                windows[key] = new VisibleApp(new Target(handle, pid), proc.ProcessName, path, Native.TitleOf(handle), area);
            }
            catch (ArgumentException) { }
            catch (InvalidOperationException) { }
            return true;
        }, IntPtr.Zero);
        return windows.Values.OrderByDescending(w => w.Area).ToList();
    }
}

sealed class Controller
{
    readonly Library library;
    readonly Dictionary<string, Show> active = new();
    readonly Dictionary<string, HashSet<uint>> observed = new();
    readonly DispatcherTimer watch;
    List<VisibleApp> windows = new();
    public event Action Changed;

    public Controller(Library library, bool watchEnabled)
    {
        this.library = library;
        Refresh(true);
        watch = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) };
        watch.Tick += (_, _) => Refresh(false);
        if (watchEnabled) watch.Start();
    }

    void Refresh(bool seed)
    {
        windows = Targets.Read(library.Profiles.Exists(p => p.AppPath != null));
        foreach (Profile p in library.Profiles)
        {
            if (!observed.TryGetValue(p.Id, out var seen)) observed[p.Id] = seen = new();
            var current = windows.FirstOrDefault(p.Matches);
            if (current == null || !seen.Add(current.Target.Pid) || library.Paused || seed) continue;
            if (p.Playback.PlayIntro && p.HasIntro) Start(p, current.Target, true);
            else if (p.Playback.LoopBackground && p.HasLoop) Start(p, current.Target, false);
        }
        Changed?.Invoke();
    }

    public void Track(Profile profile)
    {
        windows = Targets.Read(library.Profiles.Exists(p => p.AppPath != null));
        TrackVisible(profile, out _);
        Changed?.Invoke();
    }

    public void ApplyToOpenWindow(Profile profile, Target target)
    {
        Track(profile);
        if (Native.IsIconic(target.Hwnd))
        {
            if (observed.TryGetValue(profile.Id, out var seen)) seen.Remove(target.Pid);
            return;
        }
        if (library.Paused) return;
        if (profile.Playback.PlayIntro && profile.HasIntro) Start(profile, target, true);
        else if (profile.Playback.LoopBackground && profile.HasLoop) Start(profile, target, false);
    }

    public string Status(Profile p)
    {
        if (active.TryGetValue(p.Id, out var show)) return show.State;
        if (library.Paused) return "已暂停";
        if (!p.HasIntro || p.Playback.LoopBackground && !p.HasLoop) return "素材缺失";
        if (!p.Playback.PlayIntro && !p.Playback.LoopBackground) return "自动播放关闭";
        return windows.Any(p.Matches) ? "软件已打开" : "等待软件启动";
    }

    public string Preview(Profile p, bool intro)
    {
        if (library.Paused) return "请先继续全部动画，再播放预览。";
        if (intro ? !p.HasIntro : !p.HasLoop) return "找不到对应的视频素材。";
        var target = Targets.Read(p.AppPath != null).FirstOrDefault(p.Matches);
        if (target == null) return "请先打开并恢复 " + p.Name + " 的主窗口。";
        Targets.SetForegroundWindow(target.Target.Hwnd);
        return Start(p, target.Target, intro) ? null : "播放失败，可检查视频格式。";
    }

    bool Start(Profile p, Target target, bool intro)
    {
        try
        {
            Stop(p);
            Log.W($"{p.Name} PID={target.Pid} HWND={target.Hwnd} {(intro ? "开屏" : "循环")}");
            Config config = p.Playback;
            if (!intro && !config.LoopBackground)
                config = new Config { LoopBackground = true, FadeDurationSeconds = config.FadeDurationSeconds, ResidualAlpha = config.ResidualAlpha };
            active[p.Id] = new Show(target, config, p.Assets, intro, () =>
            {
                active.Remove(p.Id);
                Changed?.Invoke();
            });
            Changed?.Invoke();
            return true;
        }
        catch (Exception e)
        {
            Log.W($"播放失败 {p.Name} {e}");
            return false;
        }
    }

    public void Apply(Profile p)
    {
        if (active.TryGetValue(p.Id, out var show)) show.Apply(p.Playback);
        Changed?.Invoke();
    }

    public void Stop(Profile p)
    {
        if (active.TryGetValue(p.Id, out var show)) show.Teardown();
    }

    public void StopAll()
    {
        foreach (var show in active.Values.ToArray()) show.Teardown();
        Changed?.Invoke();
    }

    public void ResumeLoops()
    {
        windows = Targets.Read(library.Profiles.Exists(p => p.AppPath != null));
        foreach (var profile in library.Profiles)
        {
            TrackVisible(profile, out var target);
            if (target != null && profile.Playback.LoopBackground && profile.HasLoop)
                Start(profile, target.Target, false);
        }
        Changed?.Invoke();
    }

    void TrackVisible(Profile profile, out VisibleApp current)
    {
        current = windows.FirstOrDefault(profile.Matches);
        if (current == null) return;
        if (!observed.TryGetValue(profile.Id, out var seen)) observed[profile.Id] = seen = new();
        seen.Add(current.Target.Pid);
    }

    public void Shutdown()
    {
        watch.Stop();
        StopAll();
    }
}

static class MediaImport
{
    static string FindTool(string name)
    {
        string[] locations = [AppContext.BaseDirectory, Path.Combine(AppContext.BaseDirectory, "tools"), @"D:\tools\ffmpeg\bin"];
        foreach (string folder in locations.Concat((Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator)))
        {
            if (string.IsNullOrWhiteSpace(folder)) continue;
            string candidate = Path.Combine(folder.Trim(' ', '"'), name + ".exe");
            if (File.Exists(candidate)) return candidate;
        }
        throw new IOException("需要 FFmpeg 和 FFprobe 来验证并准备视频。");
    }

    internal static async Task<string> Run(string command, params string[] args)
    {
        var start = new ProcessStartInfo(FindTool(command))
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true
        };
        foreach (string arg in args) start.ArgumentList.Add(arg);
        using var process = Process.Start(start) ?? throw new IOException("无法启动 " + command + "。");
        var output = process.StandardOutput.ReadToEndAsync();
        var errors = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        string error = await errors;
        if (process.ExitCode != 0)
        {
            Log.W($"{command} {error}");
            throw new IOException("无法读取或转换这段视频，请检查文件是否可正常播放。");
        }
        return await output;
    }

    static async Task<(string Codec, string Pixels, double Length)> Probe(string input)
    {
        using var data = JsonDocument.Parse(await Run("ffprobe", "-v", "error", "-select_streams", "v:0",
            "-show_entries", "stream=codec_name,pix_fmt,duration:format=duration", "-of", "json", input));
        var streams = data.RootElement.GetProperty("streams");
        if (streams.GetArrayLength() == 0) throw new IOException("文件里没有视频画面。");
        var stream = streams[0];
        string read(JsonElement e, string key) => e.TryGetProperty(key, out var value) ? value.ToString() : "";
        var length = read(stream, "duration");
        if (!double.TryParse(length, CultureInfo.InvariantCulture, out double seconds) || seconds <= 0)
        {
            length = data.RootElement.TryGetProperty("format", out var format) ? read(format, "duration") : "";
            if (!double.TryParse(length, CultureInfo.InvariantCulture, out seconds) || seconds <= 0 || !double.IsFinite(seconds))
                throw new IOException("无法确认视频的有效时长。");
        }
        return (read(stream, "codec_name"), read(stream, "pix_fmt"), seconds);
    }

    static async Task<double> Normalize(string input, string target, bool loop)
    {
        var probe = await Probe(input);
        var args = new List<string> { "-nostdin", "-v", "error", "-xerror", "-n", "-i", input, "-map", "0:v:0" };
        if (loop) args.Add("-an");
        else args.AddRange(["-map", "0:a:0?", "-c:a", "aac", "-b:a", "192k"]);
        if (probe.Codec == "h264" && probe.Pixels == "yuv420p") args.AddRange(["-c:v", "copy"]);
        else args.AddRange(["-vf", "scale=trunc(iw/2)*2:trunc(ih/2)*2", "-c:v", "libx264", "-preset", "fast", "-crf", "19", "-pix_fmt", "yuv420p"]);
        args.AddRange(["-movflags", "+faststart", target]);
        await Run("ffmpeg", args.ToArray());
        return (await Probe(target)).Length;
    }

    public static async Task<string> EnsureLoopCover(string directory)
    {
        string video = Path.Combine(directory, "loop.mp4");
        if (!File.Exists(video)) return null;
        string cover = Path.Combine(directory, "loop-cover.jpg");
        var existing = new FileInfo(cover);
        if (existing.Exists && existing.Length > 0 && existing.LastWriteTimeUtc >= File.GetLastWriteTimeUtc(video))
            return cover;

        string stage = Path.Combine(directory, ".cover-" + Guid.NewGuid().ToString("N") + ".jpg");
        try
        {
            try
            {
                await Run("ffmpeg", "-nostdin", "-v", "error", "-n", "-i", video, "-map", "0:v:0",
                    "-frames:v", "1", "-vf", "scale=640:-2", "-q:v", "3", stage);
            }
            catch (IOException)
            {
                await Task.Run(() => WindowsThumbnail.Save(video, stage));
            }
            if (!File.Exists(stage)) throw new IOException("循环视频没有可用的封面帧。");
            File.Move(stage, cover, true);
            return cover;
        }
        finally { if (File.Exists(stage)) File.Delete(stage); }
    }

    public static async Task<(string Assets, double Length)> Prepare(string root, string intro, string loop)
    {
        string path = Path.Combine(root, "media", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        try
        {
            double length = await Normalize(intro, Path.Combine(path, "intro.mp4"), false);
            if (!string.IsNullOrWhiteSpace(loop))
            {
                string single = Path.Combine(path, "loop.mp4");
                double seconds = await Normalize(loop, single, true);
                await Run("ffmpeg", "-nostdin", "-v", "error", "-xerror", "-n", "-stream_loop", "1", "-i", single,
                    "-map", "0:v:0", "-c", "copy", "-movflags", "+faststart", Path.Combine(path, "loop-x2.mp4"));
                File.WriteAllText(Path.Combine(path, "loop-x2-period.txt"), seconds.ToString("0.000000", CultureInfo.InvariantCulture));
                await EnsureLoopCover(path);
            }
            return (path, length);
        }
        catch
        {
            try { Directory.Delete(path, true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            throw;
        }
    }
}
