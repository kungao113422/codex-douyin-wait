using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

internal enum Platform { Douyin, Bilibili }

internal static class Sites {
    internal static string Name(Platform site) {
        return site == Platform.Bilibili ? "哔哩哔哩" : "抖音";
    }

    internal static string Home(Platform site) {
        return site == Platform.Bilibili ? "https://www.bilibili.com/" : "https://www.douyin.com/?recommend=1";
    }

    internal static bool Allows(Platform site, string url) {
        Uri uri;
        if (!Uri.TryCreate(url, UriKind.Absolute, out uri) || uri.Scheme != "https" ||
            !uri.IsDefaultPort || uri.UserInfo.Length != 0) return false;
        string domain = site == Platform.Bilibili ? "bilibili.com" : "douyin.com";
        return uri.IdnHost.Equals(domain, StringComparison.OrdinalIgnoreCase) ||
            uri.IdnHost.EndsWith("." + domain, StringComparison.OrdinalIgnoreCase);
    }

    internal static Platform Read(string folder) {
        try {
            string path = Path.Combine(folder, "platform.txt");
            if (File.Exists(path) && File.ReadAllText(path).Trim() == "bilibili")
                return Platform.Bilibili;
        } catch (IOException) { } catch (UnauthorizedAccessException) { }
        return Platform.Douyin;
    }

    internal static bool Remember(string folder, Platform site) {
        try {
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, "platform.txt");
            string temp = path + ".tmp";
            File.WriteAllText(temp, site == Platform.Bilibili ? "bilibili" : "douyin");
            if (File.Exists(path)) File.Replace(temp, path, null);
            else File.Move(temp, path);
            return true;
        } catch (IOException) { return false; } catch (UnauthorizedAccessException) { return false; }
    }
}

internal sealed class Player : Form {
    const int Delay = 3000;
    readonly string folder;
    readonly Func<bool> ended;
    readonly Action<IntPtr> restore;
    readonly Stopwatch elapsed = new Stopwatch();
    readonly Timer timer = new Timer { Interval = 100 };
    readonly Panel controls = new Panel { Name = "controls" };
    readonly Label heading = new Label { Text = "这次想看什么？", AutoSize = true };
    readonly Label status = new Label { Name = "status", AutoSize = true };
    readonly Panel track = new Panel();
    readonly Panel progress = new Panel();
    readonly Button douyin, bilibili, back, home;
    readonly float scale;
    static readonly Color Ink = Color.FromArgb(24, 25, 32);
    static readonly Color Subtle = Color.FromArgb(190, 195, 210);
    static readonly Color Surface = Color.FromArgb(49, 51, 63);
    static readonly Color Pink = Color.FromArgb(255, 106, 145);
    static readonly Color Blue = Color.FromArgb(98, 209, 248);
    Platform site;
    bool started, closing, saved = true;
    WebView2 view;

    internal Player(string dataFolder, Rectangle screen, Func<bool> hasEnded, Action<IntPtr> returnFocus) {
        folder = dataFolder;
        ended = hasEnded;
        restore = returnFocus;
        site = Sites.Read(folder);
        using (Graphics g = CreateGraphics()) scale = g.DpiX / 96f;
        AutoScaleMode = AutoScaleMode.None;
        Font = new Font("Microsoft YaHei UI", 10f);
        BackColor = Ink;
        ForeColor = Color.White;
        StartPosition = FormStartPosition.Manual;
        MinimumSize = new Size(Px(530), Px(340));
        Bounds = Rectangle.Inflate(screen, -screen.Width/12, -screen.Height/16);
        Text = "选择平台 · 等待 Codex 回复";
        heading.Font = new Font(Font.FontFamily, 20f, FontStyle.Bold);
        status.ForeColor = Subtle;
        track.BackColor = Surface;
        track.Controls.Add(progress);
        douyin = MakeButton("douyin", "抖音", delegate { SelectSite(Platform.Douyin, true); });
        bilibili = MakeButton("bilibili", "哔哩哔哩", delegate { SelectSite(Platform.Bilibili, true); });
        back = MakeButton("back", "返回", delegate {
            if (view != null && view.CoreWebView2 != null && view.CoreWebView2.CanGoBack)
                view.CoreWebView2.GoBack();
        });
        home = MakeButton("home", "首页", delegate {
            if (view != null && view.CoreWebView2 != null) view.CoreWebView2.Navigate(Sites.Home(site));
            else OpenSite();
        });
        controls.BackColor = Ink;
        controls.Controls.AddRange(new Control[] {heading, status, track, douyin, bilibili, back, home});
        Controls.Add(controls);
        Resize += delegate { Arrange(); };
        timer.Tick += delegate { TickPlayer(); };
        StyleButtons();
        Arrange();
    }

    int Px(int value) { return (int)Math.Round(value * scale); }

    Button MakeButton(string name, string text, EventHandler click) {
        var b = new Button { Name = name, Text = text, FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand,
            BackColor = Surface, ForeColor = Color.White, UseVisualStyleBackColor = false };
        b.FlatAppearance.BorderSize = 0;
        b.Click += click;
        return b;
    }

    void StyleButtons() {
        Color accent = site == Platform.Bilibili ? Blue : Pink;
        progress.BackColor = accent;
        douyin.BackColor = site == Platform.Douyin ? Pink : Surface;
        bilibili.BackColor = site == Platform.Bilibili ? Blue : Surface;
        douyin.ForeColor = site == Platform.Douyin ? Ink : Color.White;
        bilibili.ForeColor = site == Platform.Bilibili ? Ink : Color.White;
        AcceptButton = site == Platform.Douyin ? douyin : bilibili;
    }

    void Arrange() {
        if (closing || WindowState == FormWindowState.Minimized) return;
        int w = ClientSize.Width, h = ClientSize.Height;
        controls.SuspendLayout();
        controls.SetBounds(0, 0, w, started ? Px(54) : h);
        heading.Visible = track.Visible = !started;
        back.Visible = home.Visible = started;
        if (!started) {
            int mid = h/2, left = (w-Px(360))/2;
            heading.Location = new Point((w-heading.PreferredWidth)/2, mid-Px(102));
            douyin.SetBounds(left, mid-Px(31), Px(174), Px(56));
            bilibili.SetBounds(left+Px(186), mid-Px(31), Px(174), Px(56));
            track.SetBounds(left, mid+Px(44), Px(360), Px(3));
            Countdown();
        } else {
            douyin.SetBounds(Px(14), Px(9), Px(86), Px(36));
            bilibili.SetBounds(Px(108), Px(9), Px(106), Px(36));
            back.SetBounds(w-Px(152), Px(9), Px(65), Px(36));
            home.SetBounds(w-Px(79), Px(9), Px(65), Px(36));
            status.Location = new Point(Px(230), (controls.Height-status.PreferredHeight)/2);
            status.Visible = status.Left + status.PreferredWidth < back.Left - Px(8);
            if (view != null) view.SetBounds(0, controls.Height, w, Math.Max(0,h-controls.Height));
        }
        controls.ResumeLayout(true);
    }

    void Countdown() {
        int ms = Math.Max(0, Delay-(int)elapsed.ElapsedMilliseconds);
        status.Text = ((ms+999)/1000) + " 秒后打开" + Sites.Name(site) + "  ·  自动记住你的选择";
        status.Location = new Point((controls.Width-status.PreferredWidth)/2, controls.Height/2+Px(62));
        progress.SetBounds(0,0,track.Width*ms/Delay,track.Height);
    }

    protected override void OnShown(EventArgs e) {
        base.OnShown(e);
        if (Ending()) { Close(); return; }
        elapsed.Start();
        timer.Start();
        Arrange();
        Activate();
        (site == Platform.Douyin ? douyin : bilibili).Focus();
    }

    bool Ending() { return closing || elapsed.Elapsed.TotalMinutes >= 30 || ended(); }

    void TickPlayer() {
        if (Ending()) { Close(); return; }
        if (started) return;
        if (elapsed.ElapsedMilliseconds >= Delay) SelectSite(site, false);
        else Countdown();
    }

    void SelectSite(Platform next, bool remember) {
        if (Ending()) { Close(); return; }
        if (remember) saved = Sites.Remember(folder, next);
        if (started && site == next && view != null) return;
        site = next;
        started = true;
        StyleButtons();
        AcceptButton = null;
        OpenSite();
    }

    void Notice(string message) {
        status.Text = message;
        Text = Sites.Name(site) + " · 等待 Codex 回复" + (saved ? "" : " · 选择未保存");
        Arrange();
    }

    // Replacing the control stops the old site's media and discards its history.
    // Asynchronous callbacks from an earlier choice must not change the current view.
    async void OpenSite() {
        if (Ending()) return;
        var old = view;
        view = null;
        if (old != null) old.Dispose();
        var chosen = site;
        var next = new WebView2();
        view = next;
        Notice("正在打开" + Sites.Name(chosen) + "…");
        try {
            next.CreationProperties = new CoreWebView2CreationProperties {
                UserDataFolder = Path.Combine(folder, "WebView2"),
                AdditionalBrowserArguments = "--autoplay-policy=no-user-gesture-required"
            };
            Controls.Add(next);
            Arrange();
            await next.EnsureCoreWebView2Async(null);
            if (view != next || Ending()) return;
            var page = next.CoreWebView2;
            page.PermissionRequested += (s,a) => { a.State = CoreWebView2PermissionState.Deny; };
            page.DownloadStarting += (s,a) => { a.Cancel = true; };
            page.NavigationStarting += (s,a) => {
                if (closing || view != next || !Sites.Allows(chosen, a.Uri)) a.Cancel = true;
            };
            page.NewWindowRequested += (s,a) => {
                a.Handled = true;
                string url = a.Uri;
                if (closing || view != next || !a.IsUserInitiated || !Sites.Allows(chosen, url)) return;
                BeginInvoke((Action)delegate {
                    if (view == next && !Ending()) page.Navigate(url);
                });
            };
            page.NavigationCompleted += async (s,a) => {
                if (view != next || Ending()) return;
                if (!a.IsSuccess) {
                    if (a.WebErrorStatus != CoreWebView2WebErrorStatus.OperationCanceled)
                        Notice("加载失败，点首页重试");
                    return;
                }
                Notice(saved ? "等待 Codex 回复" : "选择未保存");
                if (chosen == Platform.Douyin && Sites.Allows(chosen,page.Source)) {
                    try { await page.ExecuteScriptAsync(AutoPlay); } catch (Exception) { }
                }
            };
            page.Navigate(Sites.Home(chosen));
            next.Focus();
        } catch (Exception) {
            if (view != next || closing) return;
            view = null;
            next.Dispose();
            Notice("打开失败，点首页重试");
        }
    }

    protected override void OnFormClosing(FormClosingEventArgs e) {
        closing = true;
        timer.Stop();
        restore(Handle);
        base.OnFormClosing(e);
    }

    protected override void Dispose(bool disposing) {
        if (disposing) { closing = true; timer.Dispose(); }
        base.Dispose(disposing);
    }

    // Attempt the first visible video once. Leave pause, sound and scrolling to the user.
    const string AutoPlay = @"(() => {
        if (window.__codexFirstVideo) return;
        window.__codexFirstVideo = true;
        let n = 0;
        const done = () => clearInterval(id);
        const id = setInterval(() => {
            if (++n > 50) return done();
            const video = [...document.querySelectorAll('video')].find(v => {
                const r = v.getBoundingClientRect();
                return v.readyState >= 1 && r.width > 160 && r.height > 160 &&
                  r.top < innerHeight/2 && r.bottom > innerHeight/2 &&
                  r.left < innerWidth && r.right > 0;
            });
            if (!video) return;
            done();
            if (video.paused) video.play().catch(() => {});
        }, 300);
        ['pointerdown','wheel','keydown'].forEach(t => addEventListener(t,done,{once:true,capture:true}));
    })()";
}
