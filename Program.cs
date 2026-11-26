using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using WF = System.Windows.Forms;

namespace AnimationManager;

static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        string local = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AnimationManager");
        int dataIndex = Array.IndexOf(args, "--data");
        string root = dataIndex >= 0 && dataIndex + 1 < args.Length ? Path.GetFullPath(args[dataIndex + 1]) : local;
        string id = @"Local\AnimationManager" + (root == local ? "" : "." + Convert.ToHexString(
            System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(root)))[..12]);
        using var mutex = new Mutex(true, id, out bool first);
        using var signal = new EventWaitHandle(false, EventResetMode.AutoReset, id + ".Open");
        if (!first) { signal.Set(); return; }
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Startup += (_, _) =>
        {
            Directory.CreateDirectory(root);
            Log.Pathname = Path.Combine(root, "playback.log");
            try
            {
                var library = new Library(root, migrateLegacy: root == local);
                var controller = new Controller(library, !args.Contains("--no-watch"));
                var view = new Dashboard(library, controller);
                using var sourceIcon = Icon.ExtractAssociatedIcon(Environment.ProcessPath);
                var tray = new WF.NotifyIcon { Icon = (Icon)sourceIcon.Clone(), Text = "开屏动画管理器", Visible = true };
                var menu = new WF.ContextMenuStrip();
                menu.Items.Add("打开看板", null, (_, _) => view.Open());
                var pause = menu.Items.Add("暂停全部动画", null, (_, _) => view.TogglePause());
                menu.Items.Add(new WF.ToolStripSeparator());
                menu.Items.Add("退出", null, (_, _) =>
                {
                    if (!view.IsBusy) app.Shutdown();
                });
                menu.Opening += (_, _) => pause.Text = library.Paused ? "继续全部动画" : "暂停全部动画";
                tray.ContextMenuStrip = menu;
                tray.MouseClick += (_, e) => { if (e.Button == WF.MouseButtons.Left) view.Open(); };
                var registration = ThreadPool.RegisterWaitForSingleObject(signal, (_, _) =>
                    app.Dispatcher.BeginInvoke(new Action(view.Open)), null, Timeout.Infinite, false);

                app.SessionEnding += (_, _) => { view.AllowClose = true; view.Flush(); };
                app.Exit += (_, _) =>
                {
                    registration.Unregister(null);
                    controller.Shutdown();
                    tray.Visible = false;
                    tray.Icon?.Dispose();
                    tray.Dispose();
                    menu.Dispose();
                };
                app.DispatcherUnhandledException += (_, e) => Log.W(e.Exception.ToString());
                if (!args.Contains("--background")) view.Open();
                Log.W("托盘看板已就绪");
            }
            catch (Exception ex)
            {
                Log.W(ex.ToString());
                var error = new Window
                {
                    Width = 520, Height = 230, Title = "开屏动画管理器",
                    WindowStartupLocation = WindowStartupLocation.CenterScreen,
                    Content = new System.Windows.Controls.TextBlock
                    {
                        Text = "无法打开动画库。\n" + ex.Message,
                        Margin = new Thickness(25), TextWrapping = TextWrapping.Wrap, FontSize = 16
                    }
                };
                error.Closed += (_, _) => app.Shutdown();
                error.Show();
            }
        };
        app.Run();
    }
}
