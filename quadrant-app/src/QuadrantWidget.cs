using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using Forms = System.Windows.Forms;
using Drawing = System.Drawing;

namespace QuadrantDesktopWidget
{
    public class TodoItem
    {
        public string Id;
        public string ListName;
        public string Name;
        public string Body;
        public string Due;
        public string Weekly;
        public string DoneAt;
    }

    public class WxSessionItem
    {
        public string Username;
        public string Name;
        public string Title;
        public string ChatType;
        public int MessageCount;
        public string LastTime;
    }

    public class WxHitItem
    {
        public string ChatName;
        public string Sender;
        public string Time;
        public string Content;
    }

    public class WidgetConfig
    {
        public string DefaultAi = "antigravity";
        public string VaultName = "四象限工作台";
        public string VaultRoot;
        public string AiWorkdir;
        public string HubAgents;
        public string RelationAgents;
        public string RemPy;
        public string RemCmd;
        public string WxArchivePy;
        public string WxArchiveCmd;
        public bool WechatArchive = true;
        public string GeminiWebUrl = "https://gemini.google.com/app";
        public string AntigravityExe;
        public string DsExe;
        public string WorkbuddyExe = "";
        public string PythonExe = "";

        public WidgetConfig()
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            string rootDir = Path.GetFullPath(Path.Combine(baseDir, ".."));
            string localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            VaultRoot = Path.Combine(rootDir, @"vaults\四象限工作台");
            AiWorkdir = VaultRoot;
            HubAgents = Path.Combine(VaultRoot, @"00_总控台\AGENTS.md");
            RelationAgents = Path.Combine(VaultRoot, @"01_关系库\AGENTS.md");
            RemPy = Path.Combine(rootDir, @"tools\rem.py");
            RemCmd = Path.Combine(rootDir, @"tools\rem.cmd");
            WxArchivePy = Path.Combine(rootDir, @"tools\wx_archive.py");
            WxArchiveCmd = Path.Combine(rootDir, @"tools\wx-archive.cmd");
            AntigravityExe = Path.Combine(localApp, @"Programs\Antigravity\Antigravity.exe");
            DsExe = Path.Combine(localApp, @"Programs\DeepSeek Harness\DeepSeek Harness.exe");
            string wb1 = @"C:\Program Files\WorkBuddy\WorkBuddy.exe";
            string wb2 = @"C:\Program Files\WorkBuddyAI\WorkBuddyAI.exe";
            WorkbuddyExe = File.Exists(wb1) ? wb1 : (File.Exists(wb2) ? wb2 : wb1);
        }
    }

    public class WidgetLocalState
    {
        public double Left = double.NaN;
        public double Top = double.NaN;
        public string Theme = "glass"; // "glass" | "clear" | "light"
        public string NewList = "灵感池";
        public bool AlwaysOnTop = false;
    }

    public static class Program
    {
        private static Mutex _mutex;

        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr FindWindow(string lpClassName, string lpWindowName);

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        [STAThread]
        public static void Main(string[] args)
        {
            bool createdNew;
            _mutex = new Mutex(true, @"Local\QuadrantDesktopWidget_AISystem_V1", out createdNew);
            if (!createdNew)
            {
                IntPtr existing = FindWindow(null, "四象限工作台桌面组件");
                if (existing != IntPtr.Zero)
                {
                    ShowWindow(existing, 9);
                    SetForegroundWindow(existing);
                }
                return;
            }

            try { SetProcessDPIAware(); } catch { }

            try
            {
                Application app = new Application();
                app.DispatcherUnhandledException += delegate(object s, DispatcherUnhandledExceptionEventArgs ex)
                {
                    try { File.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "widget-error.log"), DateTime.Now.ToString("s") + " " + ex.Exception.ToString() + "\r\n", Encoding.UTF8); } catch { }
                    ex.Handled = true;
                };
                app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                WidgetWindow win = new WidgetWindow();
                win.Show();
                app.Run();
            }
            catch (Exception fatal)
            {
                try { File.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "widget-error.log"), DateTime.Now.ToString("s") + " FATAL: " + fatal.ToString() + "\r\n", Encoding.UTF8); } catch { }
            }
        }
    }

    public class WidgetWindow : Window
    {
        [DllImport("user32.dll")]
        private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll")]
        private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

        private const int GWL_EXSTYLE = -20;
        private const int WS_EX_TOOLWINDOW = 0x00000080;

        private readonly string _appDir;
        private readonly string _configPath;
        private readonly string _statePath;
        private WidgetConfig _cfg;
        private WidgetLocalState _local;

        private readonly string[] _quadKeys = new string[] { "重要紧急", "重要不紧急", "紧急不重要", "不重要不紧急" };
        private readonly string[] _quadIcons = new string[] { "🔴", "🟠", "🟡", "⚪" };
        private readonly string[] _quadHints = new string[] { "马上做", "排时间做", "快速处理 / 交给别人", "少做或删掉" };
        private readonly string[] _quadColors = new string[] { "#E5484D", "#F5A524", "#E9C46A", "#9BA1A6" };
        private const string IDEA_KEY = "灵感池";
        private const string IDEA_COLOR = "#8E7CC3";

        private readonly string[] _aiKeys = new string[] { "antigravity", "gemini_cli", "gemini_web", "claude", "ds", "workbuddy" };
        private readonly string[] _aiLabels = new string[] { "Antigravity", "Gemini CLI", "Gemini 网页", "Claude", "ds", "WorkBuddy" };

        private Dictionary<string, List<TodoItem>> _lists = new Dictionary<string, List<TodoItem>>();
        private List<TodoItem> _doneItems = new List<TodoItem>();
        private List<WxSessionItem> _wxSessions = new List<WxSessionItem>();
        private List<WxHitItem> _wxHits = null;
        private int _wxChatCount = 0;
        private int _wxMsgCount = 0;
        private string _wxSearchText = "";
        private string _wxSubMode = "sessions"; // "sessions" | "search" | "promises"

        private string _view = "board"; // "board" | "done" | "wechat"
        private TodoItem _selected = null;
        private string _detailMode = null; // null | "report" | "edit" | "drop"
        private string _draftNewText = "";
        private TextBox _newInputBox = null;
        private DateTime _ignoreWatcherUntil = DateTime.MinValue;

        private Border _rootCard;
        private StackPanel _mainStack;
        private Border _toastBorder;
        private TextBlock _toastText;
        private DispatcherTimer _toastTimer;
        private DispatcherTimer _pollTimer;
        private DispatcherTimer _watcherDebounce;
        private FileSystemWatcher _watcher;
        private Forms.NotifyIcon _tray;
        private Forms.ToolStripMenuItem _trayTopItem;
        private Forms.ToolStripMenuItem _trayAutoStartItem;

        // Theme palette
        private Brush _fgBrush;
        private Brush _subBrush;
        private Brush _cardBgBrush;
        private Brush _cardBorderBrush;
        private Brush _cellBgBrush;
        private Brush _ctlBgBrush;
        private Brush _ctlBorderBrush;
        private Brush _hoverBrush;
        private Brush _modalBgBrush;
        private Effect _textShadow;

        public WidgetWindow()
        {
            _appDir = AppDomain.CurrentDomain.BaseDirectory;
            _configPath = Path.Combine(_appDir, "config.json");
            _statePath = Path.Combine(_appDir, "widget-state.json");

            LoadConfigAndState();
            UpdatePalette();

            this.Title = "四象限工作台桌面组件";
            this.WindowStyle = WindowStyle.None;
            this.AllowsTransparency = true;
            this.Background = Brushes.Transparent;
            this.ResizeMode = ResizeMode.NoResize;
            this.ShowInTaskbar = false;
            this.Width = 720;
            this.SizeToContent = SizeToContent.Height;
            this.Topmost = _local.AlwaysOnTop;
            this.FontFamily = new FontFamily("Microsoft YaHei UI, PingFang SC, Segoe UI");
            this.FontSize = 13;

            BuildOuterShell();
            ApplyInitialPosition();
            InitTrayIcon();
            InitTimersAndWatcher();

            this.SourceInitialized += OnSourceInitialized;
            this.StateChanged += OnWindowStateChanged;
            this.KeyDown += OnWindowKeyDown;

            ReloadAllData();
        }

        private void OnSourceInitialized(object sender, EventArgs e)
        {
            // Hide from Alt+Tab like a real desktop widget
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            int exStyle = GetWindowLong(hwnd, GWL_EXSTYLE);
            SetWindowLong(hwnd, GWL_EXSTYLE, exStyle | WS_EX_TOOLWINDOW);
        }

        private void OnWindowStateChanged(object sender, EventArgs e)
        {
            // Keep widget visible on desktop even after Win+D / MinimizeAll
            if (this.WindowState == WindowState.Minimized)
            {
                this.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(delegate
                {
                    this.WindowState = WindowState.Normal;
                }));
            }
        }

        private void OnWindowKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape && _selected != null)
            {
                _selected = null;
                _detailMode = null;
                RenderContent();
                e.Handled = true;
            }
        }

        private void LoadConfigAndState()
        {
            _cfg = new WidgetConfig();
            JavaScriptSerializer ser = new JavaScriptSerializer();
            if (File.Exists(_configPath))
            {
                try
                {
                    Dictionary<string, object> d = ser.Deserialize<Dictionary<string, object>>(File.ReadAllText(_configPath, Encoding.UTF8));
                    if (d != null)
                    {
                        if (d.ContainsKey("defaultAi") && d["defaultAi"] != null) _cfg.DefaultAi = d["defaultAi"].ToString();
                        if (d.ContainsKey("vaultName") && d["vaultName"] != null) _cfg.VaultName = d["vaultName"].ToString();
                        if (d.ContainsKey("vaultRoot") && d["vaultRoot"] != null) _cfg.VaultRoot = d["vaultRoot"].ToString();
                        if (d.ContainsKey("aiWorkdir") && d["aiWorkdir"] != null) _cfg.AiWorkdir = d["aiWorkdir"].ToString();
                        if (d.ContainsKey("hubAgents") && d["hubAgents"] != null) _cfg.HubAgents = d["hubAgents"].ToString();
                        if (d.ContainsKey("relationAgents") && d["relationAgents"] != null) _cfg.RelationAgents = d["relationAgents"].ToString();
                        if (d.ContainsKey("remPy") && d["remPy"] != null) _cfg.RemPy = d["remPy"].ToString();
                        if (d.ContainsKey("remCmd") && d["remCmd"] != null) _cfg.RemCmd = d["remCmd"].ToString();
                        if (d.ContainsKey("wxArchivePy") && d["wxArchivePy"] != null) _cfg.WxArchivePy = d["wxArchivePy"].ToString();
                        if (d.ContainsKey("wxArchiveCmd") && d["wxArchiveCmd"] != null) _cfg.WxArchiveCmd = d["wxArchiveCmd"].ToString();
                        if (d.ContainsKey("wechatArchive") && d["wechatArchive"] != null) _cfg.WechatArchive = Convert.ToBoolean(d["wechatArchive"]);
                        if (d.ContainsKey("geminiWebUrl") && d["geminiWebUrl"] != null) _cfg.GeminiWebUrl = d["geminiWebUrl"].ToString();
                        if (d.ContainsKey("antigravityExe") && d["antigravityExe"] != null) _cfg.AntigravityExe = d["antigravityExe"].ToString();
                        if (d.ContainsKey("dsExe") && d["dsExe"] != null) _cfg.DsExe = d["dsExe"].ToString();
                        if (d.ContainsKey("workbuddyExe") && d["workbuddyExe"] != null) _cfg.WorkbuddyExe = d["workbuddyExe"].ToString();
                        if (d.ContainsKey("pythonExe") && d["pythonExe"] != null) _cfg.PythonExe = d["pythonExe"].ToString();
                    }
                }
                catch { }
            }

            _local = new WidgetLocalState();
            if (File.Exists(_statePath))
            {
                try
                {
                    Dictionary<string, object> s = ser.Deserialize<Dictionary<string, object>>(File.ReadAllText(_statePath, Encoding.UTF8));
                    if (s != null)
                    {
                        if (s.ContainsKey("left") && s["left"] != null) _local.Left = Convert.ToDouble(s["left"]);
                        if (s.ContainsKey("top") && s["top"] != null) _local.Top = Convert.ToDouble(s["top"]);
                        if (s.ContainsKey("theme") && s["theme"] != null) _local.Theme = s["theme"].ToString();
                        if (s.ContainsKey("newList") && s["newList"] != null) _local.NewList = s["newList"].ToString();
                        if (s.ContainsKey("alwaysOnTop") && s["alwaysOnTop"] != null) _local.AlwaysOnTop = Convert.ToBoolean(s["alwaysOnTop"]);
                    }
                }
                catch { }
            }
        }

        private void SaveLocalState()
        {
            try
            {
                Dictionary<string, object> s = new Dictionary<string, object>();
                s["left"] = double.IsNaN(_local.Left) ? (object)null : (object)_local.Left;
                s["top"] = double.IsNaN(_local.Top) ? (object)null : (object)_local.Top;
                s["theme"] = _local.Theme;
                s["newList"] = _local.NewList;
                s["alwaysOnTop"] = _local.AlwaysOnTop;
                JavaScriptSerializer ser = new JavaScriptSerializer();
                File.WriteAllText(_statePath, ser.Serialize(s), new UTF8Encoding(false));
            }
            catch { }
        }

        private void SaveDefaultAi(string aiKey)
        {
            _cfg.DefaultAi = aiKey;
            try
            {
                if (File.Exists(_configPath))
                {
                    JavaScriptSerializer ser = new JavaScriptSerializer();
                    Dictionary<string, object> d = ser.Deserialize<Dictionary<string, object>>(File.ReadAllText(_configPath, Encoding.UTF8));
                    if (d != null)
                    {
                        d["defaultAi"] = aiKey;
                        File.WriteAllText(_configPath, ser.Serialize(d), new UTF8Encoding(false));
                    }
                }
            }
            catch { }
        }

        private static SolidColorBrush HexBrush(string hex)
        {
            Color c = (Color)ColorConverter.ConvertFromString(hex);
            SolidColorBrush b = new SolidColorBrush(c);
            b.Freeze();
            return b;
        }

        private void UpdatePalette()
        {
            if (_local.Theme == "clear")
            {
                _fgBrush = HexBrush("#FFFFFF");
                _subBrush = HexBrush("#B8FFFFFF");
                // Alpha 0x03 keeps mouse drag/click active across transparent desktop surface
                _cardBgBrush = HexBrush("#03000000");
                _cardBorderBrush = HexBrush("#18FFFFFF");
                _cellBgBrush = HexBrush("#1A101218");
                _ctlBgBrush = HexBrush("#3814161F");
                _ctlBorderBrush = HexBrush("#48FFFFFF");
                _hoverBrush = HexBrush("#2AFFFFFF");
                _modalBgBrush = HexBrush("#F51E2029");
                DropShadowEffect ds = new DropShadowEffect();
                ds.Color = Colors.Black;
                ds.BlurRadius = 6;
                ds.ShadowDepth = 1;
                ds.Opacity = 0.9;
                ds.Freeze();
                _textShadow = ds;
            }
            else if (_local.Theme == "light")
            {
                _fgBrush = HexBrush("#1D1D1F");
                _subBrush = HexBrush("#8E1D1D1F");
                _cardBgBrush = HexBrush("#EAF6F7FA");
                _cardBorderBrush = HexBrush("#22000000");
                _cellBgBrush = HexBrush("#CCFFFFFF");
                _ctlBgBrush = HexBrush("#E6FFFFFF");
                _ctlBorderBrush = HexBrush("#26000000");
                _hoverBrush = HexBrush("#12000000");
                _modalBgBrush = HexBrush("#FCFFFFFF");
                _textShadow = null;
            }
            else // "glass" default
            {
                _local.Theme = "glass";
                _fgBrush = HexBrush("#F3F4F6");
                _subBrush = HexBrush("#9EF3F4F6");
                _cardBgBrush = HexBrush("#D61B1D26");
                _cardBorderBrush = HexBrush("#2AFFFFFF");
                _cellBgBrush = HexBrush("#16FFFFFF");
                _ctlBgBrush = HexBrush("#22FFFFFF");
                _ctlBorderBrush = HexBrush("#33FFFFFF");
                _hoverBrush = HexBrush("#24FFFFFF");
                _modalBgBrush = HexBrush("#F71E202B");
                _textShadow = null;
            }
            ApplyScrollbarTheme();
        }

        private void ApplyScrollbarTheme()
        {
            string thumbNormal = _local.Theme == "light" ? "#22000000" : "#22FFFFFF";
            string thumbHover = _local.Theme == "light" ? "#58000000" : "#62FFFFFF";
            string xaml =
                "<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'" +
                "       xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'" +
                "       TargetType='{x:Type ScrollBar}'>" +
                "  <Setter Property='Background' Value='Transparent'/>" +
                "  <Setter Property='BorderBrush' Value='Transparent'/>" +
                "  <Setter Property='Width' Value='5'/>" +
                "  <Setter Property='MinWidth' Value='5'/>" +
                "  <Setter Property='Margin' Value='2,0,0,0'/>" +
                "  <Setter Property='Template'>" +
                "    <Setter.Value>" +
                "      <ControlTemplate TargetType='{x:Type ScrollBar}'>" +
                "        <Grid Background='Transparent'>" +
                "          <Track x:Name='PART_Track' IsDirectionReversed='True' Focusable='False'>" +
                "            <Track.DecreaseRepeatButton>" +
                "              <RepeatButton Command='ScrollBar.PageUpCommand' Opacity='0' Focusable='False' IsTabStop='False'/>" +
                "            </Track.DecreaseRepeatButton>" +
                "            <Track.Thumb>" +
                "              <Thumb Focusable='False' IsTabStop='False'>" +
                "                <Thumb.Template>" +
                "                  <ControlTemplate TargetType='{x:Type Thumb}'>" +
                "                    <Border x:Name='thumbBd' Background='" + thumbNormal + "' CornerRadius='2.5'/>" +
                "                    <ControlTemplate.Triggers>" +
                "                      <Trigger Property='IsMouseOver' Value='True'>" +
                "                        <Setter TargetName='thumbBd' Property='Background' Value='" + thumbHover + "'/>" +
                "                      </Trigger>" +
                "                      <Trigger Property='IsDragging' Value='True'>" +
                "                        <Setter TargetName='thumbBd' Property='Background' Value='" + thumbHover + "'/>" +
                "                      </Trigger>" +
                "                    </ControlTemplate.Triggers>" +
                "                  </ControlTemplate>" +
                "                </Thumb.Template>" +
                "              </Thumb>" +
                "            </Track.Thumb>" +
                "            <Track.IncreaseRepeatButton>" +
                "              <RepeatButton Command='ScrollBar.PageDownCommand' Opacity='0' Focusable='False' IsTabStop='False'/>" +
                "            </Track.IncreaseRepeatButton>" +
                "          </Track>" +
                "        </Grid>" +
                "      </ControlTemplate>" +
                "    </Setter.Value>" +
                "  </Setter>" +
                "  <Style.Triggers>" +
                "    <Trigger Property='Orientation' Value='Horizontal'>" +
                "      <Setter Property='Width' Value='Auto'/>" +
                "      <Setter Property='MinWidth' Value='0'/>" +
                "      <Setter Property='Height' Value='5'/>" +
                "      <Setter Property='MinHeight' Value='5'/>" +
                "      <Setter Property='Margin' Value='0,2,0,0'/>" +
                "    </Trigger>" +
                "  </Style.Triggers>" +
                "</Style>";
            try
            {
                Style sbStyle = (Style)System.Windows.Markup.XamlReader.Parse(xaml);
                this.Resources[typeof(ScrollBar)] = sbStyle;
            }
            catch (Exception ex)
            {
                try { File.AppendAllText(Path.Combine(_appDir, "widget-error.log"), DateTime.Now.ToString("s") + " SCROLLBAR: " + ex.Message + "\r\n", Encoding.UTF8); } catch { }
            }
        }

        private void BuildOuterShell()
        {
            Grid outer = new Grid();
            outer.Margin = new Thickness(10);

            _rootCard = new Border();
            _rootCard.CornerRadius = new CornerRadius(18);
            _rootCard.BorderThickness = new Thickness(1);
            _rootCard.Padding = new Thickness(15, 13, 15, 14);

            _mainStack = new StackPanel();
            _rootCard.Child = _mainStack;
            outer.Children.Add(_rootCard);

            _toastBorder = new Border();
            _toastBorder.Background = HexBrush("#F2191C26");
            _toastBorder.BorderBrush = HexBrush("#887C5CFC");
            _toastBorder.BorderThickness = new Thickness(1.2);
            _toastBorder.CornerRadius = new CornerRadius(9);
            _toastBorder.Padding = new Thickness(14, 8, 14, 8);
            _toastBorder.HorizontalAlignment = HorizontalAlignment.Center;
            _toastBorder.VerticalAlignment = VerticalAlignment.Top;
            _toastBorder.Margin = new Thickness(0, 44, 0, 0);
            _toastBorder.Visibility = Visibility.Collapsed;
            _toastBorder.IsHitTestVisible = false;

            _toastText = new TextBlock();
            _toastText.Foreground = Brushes.White;
            _toastText.FontSize = 12;
            _toastText.TextWrapping = TextWrapping.Wrap;
            _toastText.MaxWidth = 420;
            _toastBorder.Child = _toastText;
            outer.Children.Add(_toastBorder);

            this.Content = outer;
        }

        private void ApplyInitialPosition()
        {
            Rect wa = SystemParameters.WorkArea;
            if (double.IsNaN(_local.Left) || double.IsNaN(_local.Top))
            {
                this.Left = Math.Max(wa.Left + 12, wa.Right - this.Width - 26);
                this.Top = wa.Top + 26;
            }
            else
            {
                double minX = SystemParameters.VirtualScreenLeft - this.Width + 140;
                double maxX = SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - 140;
                double minY = SystemParameters.VirtualScreenTop;
                double maxY = SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - 100;
                this.Left = Math.Max(minX, Math.Min(maxX, _local.Left));
                this.Top = Math.Max(minY, Math.Min(maxY, _local.Top));
            }
        }

        private void ResetPositionToTopRight()
        {
            Rect wa = SystemParameters.WorkArea;
            this.Left = Math.Max(wa.Left + 12, wa.Right - this.Width - 26);
            this.Top = wa.Top + 26;
            _local.Left = this.Left;
            _local.Top = this.Top;
            SaveLocalState();
            ShowToast("已复位到桌面右上角");
        }

        private void ShowToast(string msg)
        {
            _toastText.Text = msg;
            _toastBorder.Visibility = Visibility.Visible;
            if (_toastTimer == null)
            {
                _toastTimer = new DispatcherTimer();
                _toastTimer.Interval = TimeSpan.FromMilliseconds(3200);
                _toastTimer.Tick += delegate
                {
                    _toastTimer.Stop();
                    _toastBorder.Visibility = Visibility.Collapsed;
                };
            }
            _toastTimer.Stop();
            _toastTimer.Start();
        }

        private Drawing.Icon CreateQuadTrayIcon()
        {
            Drawing.Bitmap bmp = new Drawing.Bitmap(16, 16);
            using (Drawing.Graphics g = Drawing.Graphics.FromImage(bmp))
            {
                g.Clear(Drawing.Color.Transparent);
                using (Drawing.Brush b1 = new Drawing.SolidBrush(Drawing.Color.FromArgb(229, 72, 77)))
                using (Drawing.Brush b2 = new Drawing.SolidBrush(Drawing.Color.FromArgb(245, 165, 36)))
                using (Drawing.Brush b3 = new Drawing.SolidBrush(Drawing.Color.FromArgb(233, 196, 106)))
                using (Drawing.Brush b4 = new Drawing.SolidBrush(Drawing.Color.FromArgb(142, 124, 195)))
                {
                    g.FillRectangle(b1, 1, 1, 6, 6);
                    g.FillRectangle(b2, 9, 1, 6, 6);
                    g.FillRectangle(b3, 1, 9, 6, 6);
                    g.FillRectangle(b4, 9, 9, 6, 6);
                }
            }
            return Drawing.Icon.FromHandle(bmp.GetHicon());
        }

        private string GetStartupShortcutPath()
        {
            string startup = Environment.GetFolderPath(Environment.SpecialFolder.Startup);
            return Path.Combine(startup, "四象限工作台.lnk");
        }

        private void ToggleAutoStart()
        {
            string lnk = GetStartupShortcutPath();
            if (File.Exists(lnk))
            {
                try { File.Delete(lnk); } catch { }
                if (_trayAutoStartItem != null) _trayAutoStartItem.Checked = false;
                ShowToast("已关闭开机自启");
            }
            else
            {
                string exePath = System.Reflection.Assembly.GetExecutingAssembly().Location;
                string ps = string.Format(
                    "$w=New-Object -ComObject WScript.Shell; $s=$w.CreateShortcut('{0}'); $s.TargetPath='{1}'; $s.WorkingDirectory='{2}'; $s.Save()",
                    lnk.Replace("'", "''"), exePath.Replace("'", "''"), _appDir.Replace("'", "''"));
                RunHiddenProcess("powershell.exe", "-NoProfile -WindowStyle Hidden -Command \"" + ps + "\"");
                if (_trayAutoStartItem != null) _trayAutoStartItem.Checked = File.Exists(lnk);
                ShowToast("已开启开机自启");
            }
        }

        private void InitTrayIcon()
        {
            _tray = new Forms.NotifyIcon();
            _tray.Icon = CreateQuadTrayIcon();
            _tray.Text = "四象限工作台（双击显示/隐藏，右键菜单）";
            _tray.Visible = true;

            Forms.ContextMenuStrip menu = new Forms.ContextMenuStrip();
            menu.Items.Add("显示 / 隐藏看板", null, delegate
            {
                if (this.IsVisible) this.Hide();
                else { this.Show(); this.Activate(); }
            });
            menu.Items.Add("复位到右上角", null, delegate { this.Show(); ResetPositionToTopRight(); });

            _trayTopItem = new Forms.ToolStripMenuItem("窗口置顶");
            _trayTopItem.Checked = _local.AlwaysOnTop;
            _trayTopItem.Click += delegate { ToggleAlwaysOnTop(); };
            menu.Items.Add(_trayTopItem);

            menu.Items.Add("切换背景主题", null, delegate { CycleTheme(); });
            menu.Items.Add("打开 Obsidian 总控台", null, delegate { OpenObsidianHub(); });

            _trayAutoStartItem = new Forms.ToolStripMenuItem("开机自启");
            _trayAutoStartItem.Checked = File.Exists(GetStartupShortcutPath());
            _trayAutoStartItem.Click += delegate { ToggleAutoStart(); };
            menu.Items.Add(_trayAutoStartItem);

            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add("退出四象限工作台", null, delegate
            {
                _tray.Visible = false;
                _tray.Dispose();
                if (_watcher != null) _watcher.Dispose();
                Application.Current.Shutdown();
            });

            _tray.ContextMenuStrip = menu;
            _tray.DoubleClick += delegate
            {
                if (this.IsVisible)
                {
                    this.Activate();
                }
                else
                {
                    this.Show();
                    this.Activate();
                }
            };
        }

        private void InitTimersAndWatcher()
        {
            _watcherDebounce = new DispatcherTimer();
            _watcherDebounce.Interval = TimeSpan.FromMilliseconds(180);
            _watcherDebounce.Tick += delegate
            {
                _watcherDebounce.Stop();
                if (_detailMode == null)
                {
                    LoadTodos();
                    if (_view == "done") LoadDone();
                    RenderContent();
                }
            };

            try
            {
                string dataDir = Path.Combine(_cfg.VaultRoot, ".data");
                if (Directory.Exists(dataDir))
                {
                    _watcher = new FileSystemWatcher(dataDir, "todos.json");
                    _watcher.NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size;
                    FileSystemEventHandler handler = delegate
                    {
                        if (DateTime.UtcNow < _ignoreWatcherUntil) return;
                        this.Dispatcher.BeginInvoke(new Action(delegate
                        {
                            if (DateTime.UtcNow < _ignoreWatcherUntil) return;
                            _watcherDebounce.Stop();
                            _watcherDebounce.Start();
                        }));
                    };
                    _watcher.Changed += handler;
                    _watcher.Created += handler;
                    _watcher.Renamed += delegate { handler(null, null); };
                    _watcher.EnableRaisingEvents = true;
                }
            }
            catch { }

            _pollTimer = new DispatcherTimer();
            _pollTimer.Interval = TimeSpan.FromSeconds(30);
            _pollTimer.Tick += delegate
            {
                if (_view == "board" && _selected == null)
                {
                    if (_newInputBox != null && _newInputBox.IsKeyboardFocusWithin) return;
                    LoadTodos();
                    RenderContent();
                }
            };
            _pollTimer.Start();
        }

        private string QuoteArg(string arg)
        {
            if (arg == null) return "\"\"";
            if (arg.Length == 0) return "\"\"";
            bool needsQuotes = false;
            foreach (char c in arg)
            {
                if (char.IsWhiteSpace(c) || c == '"') { needsQuotes = true; break; }
            }
            if (!needsQuotes) return arg;
            StringBuilder sb = new StringBuilder();
            sb.Append('"');
            int backslashes = 0;
            foreach (char c in arg)
            {
                if (c == '\\') backslashes++;
                else if (c == '"')
                {
                    sb.Append('\\', backslashes * 2 + 1);
                    sb.Append('"');
                    backslashes = 0;
                }
                else
                {
                    if (backslashes > 0) { sb.Append('\\', backslashes); backslashes = 0; }
                    sb.Append(c);
                }
            }
            if (backslashes > 0) sb.Append('\\', backslashes * 2);
            sb.Append('"');
            return sb.ToString();
        }

        private string ResolvePythonExe()
        {
            if (!string.IsNullOrEmpty(_cfg.PythonExe) && File.Exists(_cfg.PythonExe)) return _cfg.PythonExe;
            string localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string[] versions = new string[] { "Python314", "Python313", "Python312", "Python311", "Python310", "Python39" };
            foreach (string v in versions)
            {
                string p1 = Path.Combine(@"C:\", v, "python.exe");
                if (File.Exists(p1)) return p1;
                string p2 = Path.Combine(localApp, @"Programs\Python", v, "python.exe");
                if (File.Exists(p2)) return p2;
            }
            string pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
            foreach (string dir in pathEnv.Split(';'))
            {
                if (string.IsNullOrEmpty(dir)) continue;
                string d = dir.Trim();
                if (d.IndexOf("WindowsApps", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                try
                {
                    string cand = Path.Combine(d, "python.exe");
                    if (File.Exists(cand)) return cand;
                }
                catch { }
            }
            return "python";
        }

        private string RunPythonScript(string scriptPath, params string[] pyArgs)
        {
            try
            {
                if (pyArgs != null && pyArgs.Length > 0 && pyArgs[0] != "fetch" && pyArgs[0] != "done" && pyArgs[0] != "doctor" && pyArgs[0] != "sessions" && pyArgs[0] != "search" && pyArgs[0] != "promises")
                {
                    _ignoreWatcherUntil = DateTime.UtcNow.AddMilliseconds(650);
                }

                StringBuilder sb = new StringBuilder();
                sb.Append("-X utf8 ");
                sb.Append(QuoteArg(scriptPath));
                if (pyArgs != null)
                {
                    foreach (string a in pyArgs)
                    {
                        sb.Append(' ');
                        sb.Append(QuoteArg(a));
                    }
                }
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = ResolvePythonExe();
                psi.Arguments = sb.ToString();
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                psi.StandardOutputEncoding = Encoding.UTF8;
                psi.StandardErrorEncoding = Encoding.UTF8;
                psi.EnvironmentVariables["PYTHONUTF8"] = "1";
                psi.EnvironmentVariables.Remove("PYTHONHOME");
                psi.EnvironmentVariables.Remove("PYTHONPATH");

                using (Process p = Process.Start(psi))
                {
                    string stdout = p.StandardOutput.ReadToEnd();
                    string stderr = p.StandardError.ReadToEnd();
                    p.WaitForExit(8000);
                    if (p.ExitCode != 0 && string.IsNullOrEmpty(stdout))
                    {
                        return "{\"error\":\"" + (stderr ?? "exit-" + p.ExitCode).Trim().Replace("\"", "'") + "\"}";
                    }
                    return stdout;
                }
            }
            catch (Exception ex)
            {
                return "{\"error\":\"" + ex.Message.Replace("\"", "'") + "\"}";
            }
        }

        private void RunHiddenProcess(string fileName, string arguments)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = fileName;
                psi.Arguments = arguments;
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                Process.Start(psi);
            }
            catch { }
        }

        private void ReloadAllData()
        {
            LoadTodos();
            LoadWxDoctor();
            RenderContent();
        }

        private void LoadTodos()
        {
            _lists.Clear();
            foreach (string k in _quadKeys) _lists[k] = new List<TodoItem>();
            _lists[IDEA_KEY] = new List<TodoItem>();

            string json = RunPythonScript(_cfg.RemPy, "fetch");
            try
            {
                JavaScriptSerializer ser = new JavaScriptSerializer();
                Dictionary<string, object> root = ser.Deserialize<Dictionary<string, object>>(json);
                if (root != null && root.ContainsKey("lists") && root["lists"] is Dictionary<string, object>)
                {
                    Dictionary<string, object> lm = (Dictionary<string, object>)root["lists"];
                    foreach (KeyValuePair<string, object> kv in lm)
                    {
                        if (!_lists.ContainsKey(kv.Key)) continue;
                        ArrayList arr = kv.Value as ArrayList;
                        if (arr == null) continue;
                        foreach (object o in arr)
                        {
                            Dictionary<string, object> row = o as Dictionary<string, object>;
                            if (row == null) continue;
                            TodoItem it = new TodoItem();
                            it.Id = row.ContainsKey("id") && row["id"] != null ? row["id"].ToString() : "";
                            it.ListName = kv.Key;
                            it.Name = row.ContainsKey("name") && row["name"] != null ? row["name"].ToString() : "";
                            it.Body = row.ContainsKey("body") && row["body"] != null ? row["body"].ToString() : "";
                            it.Due = row.ContainsKey("due") && row["due"] != null ? row["due"].ToString() : "";
                            it.Weekly = row.ContainsKey("weekly") && row["weekly"] != null ? row["weekly"].ToString() : "";
                            _lists[kv.Key].Add(it);
                            if (_selected != null && _selected.Id == it.Id && _detailMode == null)
                            {
                                _selected = it;
                            }
                        }
                    }
                }
            }
            catch { }
        }

        private void LoadDone()
        {
            _doneItems.Clear();
            string json = RunPythonScript(_cfg.RemPy, "done", "30");
            try
            {
                JavaScriptSerializer ser = new JavaScriptSerializer();
                Dictionary<string, object> root = ser.Deserialize<Dictionary<string, object>>(json);
                if (root != null && root.ContainsKey("done") && root["done"] is ArrayList)
                {
                    foreach (object o in (ArrayList)root["done"])
                    {
                        Dictionary<string, object> row = o as Dictionary<string, object>;
                        if (row == null) continue;
                        TodoItem it = new TodoItem();
                        it.Id = row.ContainsKey("id") && row["id"] != null ? row["id"].ToString() : "";
                        it.ListName = row.ContainsKey("list") && row["list"] != null ? row["list"].ToString() : "";
                        it.Name = row.ContainsKey("name") && row["name"] != null ? row["name"].ToString() : "";
                        it.Body = row.ContainsKey("body") && row["body"] != null ? row["body"].ToString() : "";
                        it.DoneAt = row.ContainsKey("doneAt") && row["doneAt"] != null ? row["doneAt"].ToString() : "";
                        _doneItems.Add(it);
                    }
                }
            }
            catch { }
        }

        private void LoadWxDoctor()
        {
            string json = RunPythonScript(_cfg.WxArchivePy, "doctor");
            try
            {
                JavaScriptSerializer ser = new JavaScriptSerializer();
                Dictionary<string, object> root = ser.Deserialize<Dictionary<string, object>>(json);
                if (root != null)
                {
                    if (root.ContainsKey("chat_count") && root["chat_count"] != null) _wxChatCount = Convert.ToInt32(root["chat_count"]);
                    if (root.ContainsKey("message_count") && root["message_count"] != null) _wxMsgCount = Convert.ToInt32(root["message_count"]);
                }
            }
            catch { }
        }

        private void LoadWxSessions()
        {
            LoadWxDoctor();
            _wxSessions.Clear();
            string json = RunPythonScript(_cfg.WxArchivePy, "sessions", "--limit", "25");
            try
            {
                JavaScriptSerializer ser = new JavaScriptSerializer();
                Dictionary<string, object> root = ser.Deserialize<Dictionary<string, object>>(json);
                if (root != null && root.ContainsKey("sessions") && root["sessions"] is ArrayList)
                {
                    foreach (object o in (ArrayList)root["sessions"])
                    {
                        Dictionary<string, object> r = o as Dictionary<string, object>;
                        if (r == null) continue;
                        WxSessionItem s = new WxSessionItem();
                        s.Username = r.ContainsKey("username") && r["username"] != null ? r["username"].ToString() : "";
                        s.Name = r.ContainsKey("name") && r["name"] != null ? r["name"].ToString() : "";
                        s.Title = r.ContainsKey("title") && r["title"] != null ? r["title"].ToString() : "";
                        s.ChatType = r.ContainsKey("chat_type") && r["chat_type"] != null ? r["chat_type"].ToString() : "private";
                        s.MessageCount = r.ContainsKey("message_count") && r["message_count"] != null ? Convert.ToInt32(r["message_count"]) : 0;
                        s.LastTime = r.ContainsKey("last_time") && r["last_time"] != null ? r["last_time"].ToString() : "";
                        _wxSessions.Add(s);
                    }
                }
            }
            catch { }
        }

        private void SearchWx(string kw)
        {
            _wxSearchText = kw == null ? "" : kw.Trim();
            if (_wxSearchText.Length == 0)
            {
                _wxSubMode = "sessions";
                _wxHits = null;
                RenderContent();
                return;
            }
            _wxHits = new List<WxHitItem>();
            string json = RunPythonScript(_cfg.WxArchivePy, "search", _wxSearchText, "--limit", "20");
            try
            {
                JavaScriptSerializer ser = new JavaScriptSerializer();
                Dictionary<string, object> root = ser.Deserialize<Dictionary<string, object>>(json);
                if (root != null && root.ContainsKey("hits") && root["hits"] is ArrayList)
                {
                    foreach (object o in (ArrayList)root["hits"])
                    {
                        Dictionary<string, object> r = o as Dictionary<string, object>;
                        if (r == null) continue;
                        WxHitItem h = new WxHitItem();
                        h.ChatName = r.ContainsKey("chat_name") && r["chat_name"] != null ? r["chat_name"].ToString() : "";
                        h.Sender = r.ContainsKey("sender") && r["sender"] != null ? r["sender"].ToString() : "";
                        h.Time = r.ContainsKey("time") && r["time"] != null ? r["time"].ToString() : "";
                        h.Content = r.ContainsKey("content") && r["content"] != null ? r["content"].ToString() : "";
                        _wxHits.Add(h);
                    }
                }
            }
            catch { }
            _wxSubMode = "search";
            RenderContent();
        }

        private void ScanWxPromises()
        {
            _wxHits = new List<WxHitItem>();
            string json = RunPythonScript(_cfg.WxArchivePy, "promises", "--limit", "20");
            try
            {
                JavaScriptSerializer ser = new JavaScriptSerializer();
                Dictionary<string, object> root = ser.Deserialize<Dictionary<string, object>>(json);
                if (root != null && root.ContainsKey("candidates") && root["candidates"] is ArrayList)
                {
                    foreach (object o in (ArrayList)root["candidates"])
                    {
                        Dictionary<string, object> r = o as Dictionary<string, object>;
                        if (r == null) continue;
                        WxHitItem h = new WxHitItem();
                        h.ChatName = r.ContainsKey("chat_name") && r["chat_name"] != null ? r["chat_name"].ToString() : "";
                        h.Sender = r.ContainsKey("sender") && r["sender"] != null ? r["sender"].ToString() : "";
                        h.Time = r.ContainsKey("time") && r["time"] != null ? r["time"].ToString() : "";
                        h.Content = r.ContainsKey("content") && r["content"] != null ? r["content"].ToString() : "";
                        _wxHits.Add(h);
                    }
                }
            }
            catch { }
            _wxSubMode = "promises";
            RenderContent();
        }

        // ===================== Prompts & AI Launchers =====================

        private string GetAiShortName(string key)
        {
            for (int i = 0; i < _aiKeys.Length; i++)
            {
                if (_aiKeys[i] == key) return _aiLabels[i];
            }
            return "Antigravity";
        }

        private string IsoDay(string due)
        {
            if (string.IsNullOrEmpty(due)) return "";
            if (due.Length >= 10) return due.Substring(0, 10);
            return due;
        }

        private string BuildRemHint(TodoItem it)
        {
            return string.Format(
                "\n（这条待办存在 Windows 四象限待办「{0}」列表，id：{1}。需要回写时可用 `\"{2}\"`：note / move / due / complete / drop，支持 `--plain` 直接传中文。）",
                it.ListName, it.Id, _cfg.RemCmd);
        }

        private string BuildDiscussPrompt(TodoItem it)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendFormat("我想跟你讨论一件待办：「{0}」\n所在象限：{1}\n", it.Name, it.ListName);
            if (!string.IsNullOrEmpty(it.Due))
            {
                sb.AppendFormat("截止日：{0}{1}\n", IsoDay(it.Due), string.IsNullOrEmpty(it.Weekly) ? "" : ("（每周 " + it.Weekly + " 重复）"));
            }
            if (!string.IsNullOrEmpty(it.Body))
            {
                sb.AppendFormat("备注与历史进展：\n{0}\n", it.Body);
            }
            sb.AppendFormat("\n需要背景时，先读 {0}，按它的读取顺序找这件事的项目卡。", _cfg.HubAgents);
            sb.Append("\n请先问我 2–3 个关键问题弄清现状，然后帮我把它拆成今天就能动手的最小下一步；如果你觉得它的象限放错了，也直接告诉我。");
            sb.Append(BuildRemHint(it));
            return sb.ToString();
        }

        private string BuildReportPrompt(TodoItem it, string text)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendFormat("我来汇报一件待办的进展：「{0}」（{1}）\n今天的进展：{2}\n", it.Name, it.ListName, text);
            if (!string.IsNullOrEmpty(it.Body))
            {
                sb.AppendFormat("\n待办里之前的记录：\n{0}\n", it.Body);
            }
            sb.AppendFormat("\n先读 {0}，按它的读取顺序找到这件事对应的项目卡，然后：\n", _cfg.HubAgents);
            if (_cfg.WechatArchive)
            {
                sb.AppendFormat("① 汇报里提到微信里的人、群或报价时，按 {0} 里写的本地微信归档只读工具（wx-archive）检索相关记录（只读，绝不发消息）；\n", _cfg.RelationAgents);
            }
            else
            {
                sb.Append("① 汇报里提到的人，先查关系库里有没有人物卡；\n");
            }
            sb.Append("② 把进展写进项目卡的进展日志；涉及的人同步到关系库人物卡；\n");
            sb.Append("③ 动手改文件前，先列出要改哪几个文件、各改什么，等我确认；\n");
            sb.Append("④ 最后告诉我：进度在不在正轨、下一步最小动作、可能卡在哪。");
            sb.Append(BuildRemHint(it));
            return sb.ToString();
        }

        private string BuildWxPrompt(string chatName)
        {
            if (!string.IsNullOrEmpty(chatName))
            {
                return string.Format(
                    "请先读 {0}，用本地微信只读归档工具 wx-archive 查看「{1}」的聊天记录：\n① 更新或新建对方人物卡（保留留空手填槽位，不覆盖我手填的内容）；\n② 列出明确的需求、异议、答应过对方的承诺（注明原话出处）；\n③ 动手改文件前先列修改清单等我确认；\n④ 如需回复，按人物卡聊天记录给一条回复草稿（只给草稿，不代发）。",
                    _cfg.RelationAgents, chatName);
            }
            return string.Format(
                "帮我同步最近微信跟进情况。请先读 {0}，用 wx-archive 只读扫描本地归档/导入记录与截图复盘档案，先列需要更新的人物卡和行动总台事项清单，等我确认后再写文件。",
                _cfg.RelationAgents);
        }

        private void SafeSetClipboard(string text)
        {
            try
            {
                Clipboard.SetDataObject(text, true);
            }
            catch
            {
                try { Forms.Clipboard.SetText(text); } catch { }
            }
        }

        private string FindGeminiCmd()
        {
            string npmGlobal = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "npm", "gemini.cmd");
            if (File.Exists(npmGlobal)) return npmGlobal;
            string pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
            foreach (string dir in pathEnv.Split(';'))
            {
                if (string.IsNullOrEmpty(dir)) continue;
                try
                {
                    string c1 = Path.Combine(dir.Trim(), "gemini.cmd");
                    if (File.Exists(c1)) return c1;
                }
                catch { }
            }
            return null;
        }

        private void LaunchAI(string target, string prompt)
        {
            SafeSetClipboard(prompt);

            if (target == "copy")
            {
                ShowToast("已复制完整 Prompt 到剪贴板");
                return;
            }

            if (target == "claude")
            {
                // 保留原复刻包 claude://code/new 协议唤起 + 剪贴板双保险
                string q = prompt.Length > 10000 ? prompt.Substring(0, 10000) : prompt;
                string url = "claude://code/new?q=" + Uri.EscapeDataString(q) + "&folder=" + Uri.EscapeDataString(_cfg.AiWorkdir);
                try
                {
                    Microsoft.Win32.RegistryKey proto = Microsoft.Win32.Registry.ClassesRoot.OpenSubKey("claude");
                    if (proto != null)
                    {
                        proto.Close();
                        Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
                        ShowToast("已唤起 Claude 客户端（同时已复制到剪贴板）");
                        return;
                    }
                }
                catch { }
                ShowToast("已复制问题到剪贴板（未检测到 Claude 客户端，可直接粘贴到 Claude 网页/终端）");
                return;
            }

            if (target == "gemini_web")
            {
                try
                {
                    Process.Start(new ProcessStartInfo(_cfg.GeminiWebUrl) { UseShellExecute = true });
                    ShowToast("已复制问题并打开 Gemini 网页版，按 Ctrl+V 粘贴发送");
                }
                catch
                {
                    ShowToast("问题已复制，请打开 gemini.google.com 粘贴发送");
                }
                return;
            }

            if (target == "gemini_cli")
            {
                string npmDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "npm");
                string geminiJs = Path.Combine(npmDir, @"node_modules\@google\gemini-cli\bundle\gemini.js");
                string geminiCmd = FindGeminiCmd();
                if (!File.Exists(geminiJs) && geminiCmd == null)
                {
                    ShowToast("未检测到 Gemini CLI，问题已复制到剪贴板");
                    return;
                }
                try
                {
                    // Write prompt to temp UTF-8 file and invoke bundle/gemini.js via node directly
                    // so multi-line Chinese prompts are never truncated by cmd.exe %* batch wrappers.
                    string promptFile = Path.Combine(Path.GetTempPath(), "quadrant_gemini_prompt.txt");
                    File.WriteAllText(promptFile, prompt, new UTF8Encoding(false));

                    string aiRoot = Path.GetFullPath(Path.Combine(_appDir, ".."));
                    string invokeLine = File.Exists(geminiJs)
                        ? string.Format("& node '{0}' --include-directories '{1}' -i $p", geminiJs.Replace("'", "''"), aiRoot.Replace("'", "''"))
                        : string.Format("& '{0}' --include-directories '{1}' -i $p", geminiCmd.Replace("'", "''"), aiRoot.Replace("'", "''"));

                    string psScriptPath = Path.Combine(Path.GetTempPath(), "quadrant_run_gemini.ps1");
                    string psBody = string.Format(
                        "$OutputEncoding = [System.Text.Encoding]::UTF8\r\n" +
                        "[Console]::InputEncoding = [System.Text.Encoding]::UTF8\r\n" +
                        "[Console]::OutputEncoding = [System.Text.Encoding]::UTF8\r\n" +
                        "$env:Path = '{0};' + $env:Path\r\n" +
                        "$Host.UI.RawUI.WindowTitle = 'Gemini CLI · 四象限工作台'\r\n" +
                        "Set-Location -LiteralPath '{1}'\r\n" +
                        "$p = Get-Content -LiteralPath '{2}' -Raw -Encoding UTF8\r\n" +
                        "Write-Host '>>> 已进入四象限工作台主库，正在用 Gemini CLI 直接执行待办任务...' -ForegroundColor Cyan\r\n" +
                        "{3}\r\n",
                        npmDir.Replace("'", "''"),
                        _cfg.AiWorkdir.Replace("'", "''"),
                        promptFile.Replace("'", "''"),
                        invokeLine);
                    File.WriteAllText(psScriptPath, psBody, new UTF8Encoding(true));

                    string wtExe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\WindowsApps\wt.exe");
                    ProcessStartInfo psi = new ProcessStartInfo();
                    if (File.Exists(wtExe))
                    {
                        psi.FileName = wtExe;
                        psi.Arguments = string.Format("-d {0} powershell.exe -NoProfile -NoExit -ExecutionPolicy Bypass -File {1}",
                            QuoteArg(_cfg.AiWorkdir), QuoteArg(psScriptPath));
                    }
                    else
                    {
                        psi.FileName = "powershell.exe";
                        psi.Arguments = "-NoProfile -NoExit -ExecutionPolicy Bypass -File " + QuoteArg(psScriptPath);
                        psi.WorkingDirectory = _cfg.AiWorkdir;
                    }
                    psi.UseShellExecute = true;
                    Process.Start(psi);
                    ShowToast("已拉起 Gemini CLI 终端并直接执行当前待办");
                }
                catch (Exception ex)
                {
                    ShowToast("启动 Gemini CLI 失败（问题已复制）：" + ex.Message);
                }
                return;
            }

            if (target == "workbuddy")
            {
                try
                {
                    string wbExe = _cfg.WorkbuddyExe;
                    if (string.IsNullOrEmpty(wbExe) || !File.Exists(wbExe))
                    {
                        if (File.Exists(@"C:\Program Files\WorkBuddy\WorkBuddy.exe")) wbExe = @"C:\Program Files\WorkBuddy\WorkBuddy.exe";
                        else if (File.Exists(@"C:\Program Files\WorkBuddyAI\WorkBuddyAI.exe")) wbExe = @"C:\Program Files\WorkBuddyAI\WorkBuddyAI.exe";
                    }
                    if (!string.IsNullOrEmpty(wbExe) && File.Exists(wbExe))
                    {
                        ProcessStartInfo psi = new ProcessStartInfo();
                        psi.FileName = wbExe;
                        psi.WorkingDirectory = _cfg.AiWorkdir;
                        psi.UseShellExecute = true;
                        Process.Start(psi);
                        ShowToast("问题已复制并唤起 WorkBuddy，在对话框按 Ctrl+V 粘贴发送");
                    }
                    else
                    {
                        ShowToast("未检测到 WorkBuddy（可在 config.json 的 workbuddyExe 指定路径）；问题已复制到剪贴板");
                    }
                }
                catch (Exception ex)
                {
                    ShowToast("唤起 WorkBuddy 失败（问题已复制）：" + ex.Message);
                }
                return;
            }

            if (target == "ds")
            {
                try
                {
                    if (!string.IsNullOrEmpty(_cfg.DsExe) && File.Exists(_cfg.DsExe))
                    {
                        ProcessStartInfo psi = new ProcessStartInfo();
                        psi.FileName = _cfg.DsExe;
                        psi.UseShellExecute = true;
                        Process.Start(psi);
                        ShowToast("问题已复制并唤起 DeepSeek Harness，在对话框按 Ctrl+V 粘贴发送");
                    }
                    else
                    {
                        ShowToast("未检测到 DeepSeek Harness（可在 config.json 的 dsExe 指定路径）；问题已复制到剪贴板");
                    }
                }
                catch (Exception ex)
                {
                    ShowToast("唤起 DeepSeek Harness 失败（问题已复制）：" + ex.Message);
                }
                return;
            }

            // Default: antigravity
            try
            {
                if (!string.IsNullOrEmpty(_cfg.AntigravityExe) && File.Exists(_cfg.AntigravityExe))
                {
                    ProcessStartInfo psi = new ProcessStartInfo();
                    psi.FileName = _cfg.AntigravityExe;
                    psi.Arguments = QuoteArg(_cfg.AiWorkdir);
                    psi.UseShellExecute = true;
                    Process.Start(psi);
                    ShowToast("问题已复制并唤起 Antigravity，在对话框按 Ctrl+V 粘贴发送");
                    return;
                }
            }
            catch { }
            ShowToast("问题已复制，请切到 Antigravity 对话框按 Ctrl+V 粘贴发送");
        }

        private void OpenObsidianHub()
        {
            string uri = "obsidian://open?vault=" + Uri.EscapeDataString(_cfg.VaultName) + "&file=" + Uri.EscapeDataString("00_总控台/00_总索引");
            try
            {
                Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true });
            }
            catch
            {
                ShowToast("打开 Obsidian 链接失败，请确认已将主库加入 Obsidian");
            }
        }

        private void CycleTheme()
        {
            if (_local.Theme == "glass") _local.Theme = "clear";
            else if (_local.Theme == "clear") _local.Theme = "light";
            else _local.Theme = "glass";

            SaveLocalState();
            UpdatePalette();
            RenderContent();
            string label = _local.Theme == "clear" ? "透明（壁纸直显）" : (_local.Theme == "light" ? "浅色" : "深色毛玻璃");
            ShowToast("背景主题：" + label);
        }

        private void ToggleAlwaysOnTop()
        {
            _local.AlwaysOnTop = !_local.AlwaysOnTop;
            this.Topmost = _local.AlwaysOnTop;
            if (_trayTopItem != null) _trayTopItem.Checked = _local.AlwaysOnTop;
            SaveLocalState();
            RenderContent();
            ShowToast(_local.AlwaysOnTop ? "已开启窗口置顶" : "已切回桌面常规层级");
        }

        // ===================== UI Helpers & Render =====================

        private TextBlock MakeText(string text, double size, FontWeight weight, Brush fg, bool shadow)
        {
            TextBlock tb = new TextBlock();
            tb.Text = text ?? "";
            tb.FontSize = size;
            tb.FontWeight = weight;
            tb.Foreground = fg;
            if (shadow && _textShadow != null) tb.Effect = _textShadow;
            return tb;
        }

        private Button MakeBtn(string text, bool mini, Brush accentBg, Brush customBorder, RoutedEventHandler onClick, string tooltip = null)
        {
            Button b = new Button();
            b.Cursor = Cursors.Hand;
            if (!string.IsNullOrEmpty(tooltip)) b.ToolTip = tooltip;

            ControlTemplate tpl = new ControlTemplate(typeof(Button));
            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border));
            bd.Name = "bd";
            bd.SetValue(Border.BackgroundProperty, accentBg != null ? accentBg : _ctlBgBrush);
            bd.SetValue(Border.BorderBrushProperty, customBorder != null ? customBorder : (accentBg != null ? accentBg : _ctlBorderBrush));
            bd.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(mini ? 7 : 9));
            bd.SetValue(Border.PaddingProperty, mini ? new Thickness(8, 3, 8, 3) : new Thickness(11, 6, 11, 6));

            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);
            tpl.VisualTree = bd;

            Trigger hover = new Trigger();
            hover.Property = UIElement.IsMouseOverProperty;
            hover.Value = true;
            hover.Setters.Add(new Setter(UIElement.OpacityProperty, 0.86, "bd"));
            tpl.Triggers.Add(hover);

            b.Template = tpl;
            TextBlock tb = new TextBlock();
            tb.Text = text;
            tb.FontSize = mini ? 11.5 : 12.5;
            tb.FontWeight = accentBg != null ? FontWeights.SemiBold : FontWeights.Normal;
            tb.Foreground = accentBg != null ? Brushes.White : _fgBrush;
            b.Content = tb;

            if (onClick != null) b.Click += onClick;
            return b;
        }

        private Brush GetAiAccent(string key)
        {
            if (key == "claude") return HexBrush("#C96442");
            if (key == "gemini_web") return HexBrush("#4285F4");
            if (key == "gemini_cli") return HexBrush("#2A9D8F");
            if (key == "ds") return HexBrush("#4D6BFE");
            if (key == "workbuddy") return HexBrush("#18A058");
            return HexBrush("#7C5CFC");
        }

        private void AttachImeSafeEnter(TextBox box, Action onSubmit)
        {
            // Never use a sticky boolean flag on Key.ImeProcessed (which stays true when switching IME or committing raw ASCII).
            // On WPF's bubbling KeyDown, IME composition Enter arrives as Key.ImeProcessed (NOT Key.Enter).
            // A short timestamp guard handles third-party IMEs that emit Key.Enter right after committing text.
            DateTime lastImeTextCommitUtc = DateTime.MinValue;
            TextCompositionManager.AddPreviewTextInputHandler(box, delegate(object s, TextCompositionEventArgs tc)
            {
                if (tc.Text != "\r" && tc.Text != "\n")
                {
                    lastImeTextCommitUtc = DateTime.UtcNow;
                }
            });
            box.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Shift) == 0)
                {
                    if ((DateTime.UtcNow - lastImeTextCommitUtc).TotalMilliseconds < 70)
                    {
                        return;
                    }
                    e.Handled = true;
                    onSubmit();
                }
            };
        }

        private void RenderContent()
        {
            _rootCard.Background = _cardBgBrush;
            _rootCard.BorderBrush = _cardBorderBrush;
            _mainStack.Children.Clear();

            _mainStack.Children.Add(BuildHeader());
            if (_view == "board")
            {
                _mainStack.Children.Add(BuildAddBar());
            }

            if (_selected != null)
            {
                _mainStack.Children.Add(BuildDetailPanel(_selected));
            }
            else if (_view == "done")
            {
                _mainStack.Children.Add(BuildDoneView());
            }
            else if (_view == "wechat")
            {
                _mainStack.Children.Add(BuildWechatView());
            }
            else
            {
                _mainStack.Children.Add(BuildQuadrantBoard());
            }
        }

        private UIElement BuildHeader()
        {
            DockPanel bar = new DockPanel();
            bar.Margin = new Thickness(0, 0, 0, 10);
            bar.Background = HexBrush("#02000000"); // hit-testable for dragging
            bar.Cursor = Cursors.SizeAll;
            bar.ToolTip = "按住标题栏拖动位置 · 双击复位右上角 · 右下角托盘图标可隐藏/退出";

            bar.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (e.ClickCount == 2)
                {
                    ResetPositionToTopRight();
                    e.Handled = true;
                    return;
                }
                if (e.ButtonState == MouseButtonState.Pressed)
                {
                    try
                    {
                        this.DragMove();
                        _local.Left = this.Left;
                        _local.Top = this.Top;
                        SaveLocalState();
                    }
                    catch { }
                }
            };

            StackPanel titleBox = new StackPanel();
            titleBox.Orientation = Orientation.Horizontal;
            titleBox.VerticalAlignment = VerticalAlignment.Center;
            TextBlock t1 = MakeText("四象限", 17, FontWeights.Bold, _fgBrush, true);
            string[] wkNames = new string[] { "周日", "周一", "周二", "周三", "周四", "周五", "周六" };
            DateTime now = DateTime.Now;
            string dateStr = string.Format("{0}月{1}日 {2}", now.Month, now.Day, wkNames[(int)now.DayOfWeek]);
            TextBlock t2 = MakeText(dateStr, 12, FontWeights.Normal, _subBrush, true);
            t2.Margin = new Thickness(8, 3, 0, 0);
            titleBox.Children.Add(t1);
            titleBox.Children.Add(t2);
            DockPanel.SetDock(titleBox, Dock.Left);
            bar.Children.Add(titleBox);

            WrapPanel tools = new WrapPanel();
            tools.HorizontalAlignment = HorizontalAlignment.Right;
            tools.VerticalAlignment = VerticalAlignment.Center;

            // Default AI cycling button (avoids ugly Win32 white dropdown popup in transparent mode)
            string curAiLabel = GetAiShortName(_cfg.DefaultAi);
            Button aiBtn = MakeBtn("🤖 " + curAiLabel, true, null, GetAiAccent(_cfg.DefaultAi), delegate
            {
                int idx = Array.IndexOf(_aiKeys, _cfg.DefaultAi);
                string next = _aiKeys[(idx + 1) % _aiKeys.Length];
                SaveDefaultAi(next);
                RenderContent();
                ShowToast("默认讨论 AI 已切为：" + GetAiShortName(next) + "（详情内各端按钮仍可随时任选）");
            }, "点击切换默认 AI（Antigravity / Gemini CLI / Gemini 网页 / Claude / ds）");
            aiBtn.Margin = new Thickness(4, 0, 0, 0);
            tools.Children.Add(aiBtn);

            Button doneBtn = MakeBtn(_view == "done" ? "← 看板" : "✓ 已完成", true, _view == "done" ? HexBrush("#C96442") : null, null, delegate
            {
                _selected = null;
                _detailMode = null;
                if (_view == "done") _view = "board";
                else { _view = "done"; LoadDone(); }
                RenderContent();
            });
            doneBtn.Margin = new Thickness(5, 0, 0, 0);
            tools.Children.Add(doneBtn);

            Button wxBtn = MakeBtn(_view == "wechat" ? "← 看板" : string.Format("💬 微信({0})", _wxChatCount), true, _view == "wechat" ? HexBrush("#2A9D8F") : null, null, delegate
            {
                _selected = null;
                _detailMode = null;
                if (_view == "wechat") _view = "board";
                else { _view = "wechat"; LoadWxSessions(); }
                RenderContent();
            }, "本地合规微信归档只读检索");
            wxBtn.Margin = new Thickness(5, 0, 0, 0);
            tools.Children.Add(wxBtn);

            Button obsBtn = MakeBtn("📓 总控台", true, null, null, delegate { OpenObsidianHub(); }, "在 Obsidian 中打开 00_总控台/00_总索引");
            obsBtn.Margin = new Thickness(5, 0, 0, 0);
            tools.Children.Add(obsBtn);

            string themeLabel = _local.Theme == "clear" ? "透明" : (_local.Theme == "light" ? "浅色" : "毛玻璃");
            Button themeBtn = MakeBtn("◐ " + themeLabel, true, null, null, delegate { CycleTheme(); }, "切换背景：毛玻璃 / 透明 / 浅色");
            themeBtn.Margin = new Thickness(5, 0, 0, 0);
            tools.Children.Add(themeBtn);

            Button pinBtn = MakeBtn(_local.AlwaysOnTop ? "📌 置顶中" : "📌", true, _local.AlwaysOnTop ? HexBrush("#7C5CFC") : null, null, delegate { ToggleAlwaysOnTop(); }, "切换窗口是否始终置顶");
            pinBtn.Margin = new Thickness(5, 0, 0, 0);
            tools.Children.Add(pinBtn);

            Button hideBtn = MakeBtn("—", true, null, null, delegate
            {
                this.Hide();
                _tray.ShowBalloonTip(1800, "四象限工作台仍在运行", "双击右下角托盘四色小图标即可重新呼出桌面看板。", Forms.ToolTipIcon.Info);
            }, "最小化隐藏到右下角系统托盘");
            hideBtn.Margin = new Thickness(5, 0, 0, 0);
            tools.Children.Add(hideBtn);

            bar.Children.Add(tools);
            return bar;
        }

        private UIElement BuildAddBar()
        {
            Grid g = new Grid();
            g.Margin = new Thickness(0, 0, 0, 10);
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Border boxWrap = new Border();
            boxWrap.Background = _ctlBgBrush;
            boxWrap.BorderBrush = _ctlBorderBrush;
            boxWrap.BorderThickness = new Thickness(1);
            boxWrap.CornerRadius = new CornerRadius(8);
            boxWrap.Padding = new Thickness(8, 4, 8, 4);

            Grid boxGrid = new Grid();
            TextBox input = new TextBox();
            _newInputBox = input;
            input.Text = _draftNewText ?? "";
            input.Background = Brushes.Transparent;
            input.BorderThickness = new Thickness(0);
            input.Foreground = _fgBrush;
            input.CaretBrush = _fgBrush;
            input.FontSize = 13;
            input.VerticalContentAlignment = VerticalAlignment.Center;

            TextBlock placeholder = MakeText("＋ 新事项，输入后按回车或点右侧「添加」", 12.5, FontWeights.Normal, _subBrush, false);
            placeholder.IsHitTestVisible = false;
            placeholder.VerticalAlignment = VerticalAlignment.Center;
            placeholder.Margin = new Thickness(2, 0, 0, 0);
            placeholder.Visibility = string.IsNullOrEmpty(input.Text) ? Visibility.Visible : Visibility.Collapsed;
            input.TextChanged += delegate
            {
                _draftNewText = input.Text ?? "";
                placeholder.Visibility = string.IsNullOrEmpty(input.Text) ? Visibility.Visible : Visibility.Collapsed;
            };

            boxGrid.Children.Add(placeholder);
            boxGrid.Children.Add(input);
            boxWrap.Child = boxGrid;
            Grid.SetColumn(boxWrap, 0);
            g.Children.Add(boxWrap);

            string[] allNames = new string[] { "灵感池", "重要紧急", "重要不紧急", "紧急不重要", "不重要不紧急" };
            string[] allIcons = new string[] { "💡", "🔴", "🟠", "🟡", "⚪" };

            Button listBtn = MakeBtn("💡 " + _local.NewList, false, null, null, null, "点击切换新事项默认进入的象限");
            int curIdx = Array.IndexOf(allNames, _local.NewList);
            if (curIdx < 0) curIdx = 0;
            ((TextBlock)listBtn.Content).Text = allIcons[curIdx] + " " + allNames[curIdx];
            listBtn.Margin = new Thickness(6, 0, 0, 0);
            listBtn.Click += delegate
            {
                int i = Array.IndexOf(allNames, _local.NewList);
                int ni = (i + 1) % allNames.Length;
                _local.NewList = allNames[ni];
                SaveLocalState();
                ((TextBlock)listBtn.Content).Text = allIcons[ni] + " " + allNames[ni];
            };
            Grid.SetColumn(listBtn, 1);
            g.Children.Add(listBtn);

            Action submitNew = delegate
            {
                string title = (input.Text ?? "").Trim();
                if (title.Length == 0)
                {
                    ShowToast("请先输入待办事项内容");
                    input.Focus();
                    return;
                }
                string targetList = _local.NewList;
                string res = RunPythonScript(_cfg.RemPy, "add", "--plain", targetList, title);
                string trimmed = (res ?? "").Trim();
                if (trimmed.StartsWith("{") && trimmed.Contains("error"))
                {
                    ShowToast("添加失败：" + trimmed);
                    return;
                }
                _draftNewText = "";
                input.Text = "";
                LoadTodos();
                RenderContent();
                ShowToast("✅ 已加入「" + targetList + "」：" + (title.Length > 18 ? title.Substring(0, 18) + "…" : title));
                this.Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(delegate
                {
                    if (_newInputBox != null) _newInputBox.Focus();
                }));
            };

            AttachImeSafeEnter(input, submitNew);

            Button addBtn = MakeBtn("添加", false, HexBrush("#7C5CFC"), null, delegate { submitNew(); });
            addBtn.Margin = new Thickness(6, 0, 0, 0);
            Grid.SetColumn(addBtn, 2);
            g.Children.Add(addBtn);

            return g;
        }

        private UIElement BuildDueBadge(string due)
        {
            if (string.IsNullOrEmpty(due)) return null;
            DateTime dtDue;
            if (!DateTime.TryParse(due, out dtDue)) return null;
            DateTime dDay = dtDue.Date;
            DateTime today = DateTime.Now.Date;

            string text;
            Brush bg;
            Brush fg;
            if (dDay < today)
            {
                text = "逾期";
                bg = HexBrush("#E5484D");
                fg = Brushes.White;
            }
            else if (dDay == today)
            {
                text = "今天";
                bg = HexBrush("#F5A524");
                fg = HexBrush("#1A1A1A");
            }
            else
            {
                text = string.Format("{0}/{1}", dDay.Month, dDay.Day);
                bg = _hoverBrush;
                fg = _fgBrush;
            }

            Border b = new Border();
            b.Background = bg;
            b.CornerRadius = new CornerRadius(5);
            b.Padding = new Thickness(5, 1, 5, 1);
            b.Margin = new Thickness(5, 0, 0, 0);
            b.VerticalAlignment = VerticalAlignment.Center;
            TextBlock tb = MakeText(text, 10.5, FontWeights.SemiBold, fg, false);
            b.Child = tb;
            return b;
        }

        private UIElement BuildQuadrantBoard()
        {
            StackPanel sp = new StackPanel();

            UniformGrid grid = new UniformGrid();
            grid.Columns = 2;
            grid.Rows = 2;

            for (int i = 0; i < 4; i++)
            {
                string qKey = _quadKeys[i];
                string qIcon = _quadIcons[i];
                string qHint = _quadHints[i];
                Brush qColor = HexBrush(_quadColors[i]);
                List<TodoItem> items = _lists.ContainsKey(qKey) ? _lists[qKey] : new List<TodoItem>();

                Border cell = new Border();
                cell.Background = _cellBgBrush;
                cell.CornerRadius = new CornerRadius(11);
                cell.Margin = new Thickness(i % 2 == 0 ? 0 : 5, i < 2 ? 0 : 8, i % 2 == 0 ? 5 : 0, 0);
                cell.MinHeight = 132;

                StackPanel cellInner = new StackPanel();
                Border topBar = new Border();
                topBar.Height = 3;
                topBar.Background = qColor;
                topBar.CornerRadius = new CornerRadius(11, 11, 0, 0);
                cellInner.Children.Add(topBar);

                StackPanel pad = new StackPanel();
                pad.Margin = new Thickness(10, 7, 10, 8);

                DockPanel chead = new DockPanel();
                chead.Margin = new Thickness(0, 0, 0, 5);
                TextBlock hLeft = MakeText(qIcon + " " + qKey, 13, FontWeights.SemiBold, _fgBrush, true);
                TextBlock hRight = MakeText(string.Format("{0} · {1}", qHint, items.Count), 11, FontWeights.Normal, _subBrush, true);
                hRight.HorizontalAlignment = HorizontalAlignment.Right;
                DockPanel.SetDock(hLeft, Dock.Left);
                chead.Children.Add(hLeft);
                chead.Children.Add(hRight);
                pad.Children.Add(chead);

                ScrollViewer sv = new ScrollViewer();
                sv.MaxHeight = 175;
                sv.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
                StackPanel listStack = new StackPanel();

                if (items.Count == 0)
                {
                    TextBlock empty = MakeText("—", 12, FontWeights.Normal, _subBrush, true);
                    empty.Margin = new Thickness(6, 4, 0, 4);
                    listStack.Children.Add(empty);
                }
                else
                {
                    foreach (TodoItem it in items)
                    {
                        TodoItem captured = it;
                        Border row = new Border();
                        row.Background = Brushes.Transparent;
                        row.CornerRadius = new CornerRadius(7);
                        row.Padding = new Thickness(7, 5, 7, 5);
                        row.Cursor = Cursors.Hand;
                        if (!string.IsNullOrEmpty(captured.Body)) row.ToolTip = captured.Body;
                        row.MouseEnter += delegate { row.Background = _hoverBrush; };
                        row.MouseLeave += delegate { row.Background = Brushes.Transparent; };
                        row.MouseLeftButtonUp += delegate
                        {
                            _selected = captured;
                            _detailMode = null;
                            RenderContent();
                        };

                        Grid rg = new Grid();
                        rg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                        rg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                        rg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                        rg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                        TextBlock nameTb = MakeText(captured.Name, 12.8, FontWeights.Normal, _fgBrush, true);
                        nameTb.TextTrimming = TextTrimming.CharacterEllipsis;
                        Grid.SetColumn(nameTb, 0);
                        rg.Children.Add(nameTb);

                        if (!string.IsNullOrEmpty(captured.Weekly))
                        {
                            TextBlock wkTb = MakeText("🔁", 10.5, FontWeights.Normal, _subBrush, false);
                            wkTb.Margin = new Thickness(4, 0, 0, 0);
                            Grid.SetColumn(wkTb, 1);
                            rg.Children.Add(wkTb);
                        }
                        if (!string.IsNullOrEmpty(captured.Body))
                        {
                            TextBlock dotTb = MakeText("≡", 11, FontWeights.Bold, _subBrush, true);
                            dotTb.Margin = new Thickness(4, 0, 0, 0);
                            Grid.SetColumn(dotTb, 2);
                            rg.Children.Add(dotTb);
                        }
                        UIElement badge = BuildDueBadge(captured.Due);
                        if (badge != null)
                        {
                            Grid.SetColumn(badge, 3);
                            rg.Children.Add(badge);
                        }

                        row.Child = rg;
                        listStack.Children.Add(row);
                    }
                }
                sv.Content = listStack;
                pad.Children.Add(sv);
                cellInner.Children.Add(pad);
                cell.Child = cellInner;
                grid.Children.Add(cell);
            }
            sp.Children.Add(grid);

            // 灵感池
            List<TodoItem> ideas = _lists.ContainsKey(IDEA_KEY) ? _lists[IDEA_KEY] : new List<TodoItem>();
            Border ideaBox = new Border();
            ideaBox.Background = _cellBgBrush;
            ideaBox.CornerRadius = new CornerRadius(11);
            ideaBox.Margin = new Thickness(0, 9, 0, 0);

            StackPanel ideaInner = new StackPanel();
            Border ideaBar = new Border();
            ideaBar.Height = 3;
            ideaBar.Background = HexBrush(IDEA_COLOR);
            ideaBar.CornerRadius = new CornerRadius(11, 11, 0, 0);
            ideaInner.Children.Add(ideaBar);

            StackPanel ideaPad = new StackPanel();
            ideaPad.Margin = new Thickness(10, 7, 10, 8);

            DockPanel ihead = new DockPanel();
            ihead.Margin = new Thickness(0, 0, 0, 5);
            TextBlock iLeft = MakeText("💡 灵感池", 13, FontWeights.SemiBold, _fgBrush, true);
            TextBlock iRight = MakeText(string.Format("点开可移进象限、讨论或放弃 · {0}", ideas.Count), 11, FontWeights.Normal, _subBrush, true);
            iRight.HorizontalAlignment = HorizontalAlignment.Right;
            DockPanel.SetDock(iLeft, Dock.Left);
            ihead.Children.Add(iLeft);
            ihead.Children.Add(iRight);
            ideaPad.Children.Add(ihead);

            if (ideas.Count == 0)
            {
                TextBlock none = MakeText("随手在顶部输入想法按回车，默认收进这里", 11.5, FontWeights.Normal, _subBrush, true);
                none.Margin = new Thickness(4, 2, 0, 2);
                ideaPad.Children.Add(none);
            }
            else
            {
                ScrollViewer isv = new ScrollViewer();
                isv.MaxHeight = 96;
                isv.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
                WrapPanel chips = new WrapPanel();
                foreach (TodoItem it in ideas)
                {
                    TodoItem cap = it;
                    Border chip = new Border();
                    chip.Background = HexBrush("#488E7CC3");
                    chip.BorderBrush = HexBrush("#788E7CC3");
                    chip.BorderThickness = new Thickness(1);
                    chip.CornerRadius = new CornerRadius(13);
                    chip.Padding = new Thickness(10, 4, 10, 4);
                    chip.Margin = new Thickness(0, 0, 6, 5);
                    chip.Cursor = Cursors.Hand;
                    TextBlock ctb = MakeText(cap.Name, 12, FontWeights.Normal, _fgBrush, true);
                    ctb.MaxWidth = 300;
                    ctb.TextTrimming = TextTrimming.CharacterEllipsis;
                    chip.Child = ctb;
                    chip.MouseLeftButtonUp += delegate
                    {
                        _selected = cap;
                        _detailMode = null;
                        RenderContent();
                    };
                    chips.Children.Add(chip);
                }
                isv.Content = chips;
                ideaPad.Children.Add(isv);
            }

            ideaInner.Children.Add(ideaPad);
            ideaBox.Child = ideaInner;
            sp.Children.Add(ideaBox);

            return sp;
        }

        private UIElement BuildDetailPanel(TodoItem it)
        {
            Border box = new Border();
            box.Background = _modalBgBrush;
            box.BorderBrush = _cardBorderBrush;
            box.BorderThickness = new Thickness(1);
            box.CornerRadius = new CornerRadius(14);
            box.Padding = new Thickness(15, 13, 15, 14);

            StackPanel sp = new StackPanel();

            DockPanel dhead = new DockPanel();
            TextBlock dlist = MakeText(it.ListName, 11.5, FontWeights.SemiBold, _subBrush, false);
            Button closeBtn = MakeBtn("✕ 关闭", true, null, null, delegate
            {
                _selected = null;
                _detailMode = null;
                RenderContent();
            });
            closeBtn.HorizontalAlignment = HorizontalAlignment.Right;
            DockPanel.SetDock(dlist, Dock.Left);
            dhead.Children.Add(dlist);
            dhead.Children.Add(closeBtn);
            sp.Children.Add(dhead);

            TextBlock dname = MakeText(it.Name, 15.5, FontWeights.SemiBold, _fgBrush, false);
            dname.TextWrapping = TextWrapping.Wrap;
            dname.Margin = new Thickness(0, 6, 0, 8);
            sp.Children.Add(dname);

            if (!string.IsNullOrEmpty(it.Body))
            {
                Border bodyBox = new Border();
                bodyBox.Background = _cellBgBrush;
                bodyBox.BorderBrush = _cardBorderBrush;
                bodyBox.BorderThickness = new Thickness(1);
                bodyBox.CornerRadius = new CornerRadius(8);
                bodyBox.Padding = new Thickness(10, 8, 10, 8);
                bodyBox.Margin = new Thickness(0, 0, 0, 10);
                ScrollViewer bsv = new ScrollViewer();
                bsv.MaxHeight = 160;
                bsv.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
                TextBlock btb = MakeText(it.Body, 12.2, FontWeights.Normal, _fgBrush, false);
                btb.TextWrapping = TextWrapping.Wrap;
                bsv.Content = btb;
                bodyBox.Child = bsv;
                sp.Children.Add(bodyBox);
            }
            else
            {
                TextBlock empty = MakeText("还没有备注或进展记录", 12, FontWeights.Normal, _subBrush, false);
                empty.Margin = new Thickness(0, 0, 0, 10);
                sp.Children.Add(empty);
            }

            string defAi = _cfg.DefaultAi;
            string defShort = GetAiShortName(defAi);

            if (_detailMode == "report")
            {
                TextBox repBox = new TextBox();
                repBox.AcceptsReturn = true;
                repBox.TextWrapping = TextWrapping.Wrap;
                repBox.MinHeight = 76;
                repBox.MaxHeight = 140;
                repBox.Background = _ctlBgBrush;
                repBox.Foreground = _fgBrush;
                repBox.CaretBrush = _fgBrush;
                repBox.BorderBrush = _ctlBorderBrush;
                repBox.Padding = new Thickness(8, 6, 8, 6);
                repBox.Margin = new Thickness(0, 0, 0, 8);
                sp.Children.Add(repBox);

                Action<string> submitReport = delegate(string targetAi)
                {
                    string txt = (repBox.Text ?? "").Trim();
                    if (txt.Length == 0) { ShowToast("请先输入一句进展"); return; }
                    RunPythonScript(_cfg.RemPy, "note", "--plain", it.Id, txt);
                    if (!string.IsNullOrEmpty(targetAi))
                    {
                        LaunchAI(targetAi, BuildReportPrompt(it, txt));
                    }
                    else
                    {
                        ShowToast("进展已记进待办备注");
                    }
                    _selected = null;
                    _detailMode = null;
                    LoadTodos();
                    RenderContent();
                };

                WrapPanel rBtns = new WrapPanel();
                rBtns.Children.Add(MakeBtn("📝 只记下来", false, null, null, delegate { submitReport(null); }));
                Button rPrimary = MakeBtn("📝 记下并让 " + defShort + " 跟进", false, GetAiAccent(defAi), null, delegate { submitReport(defAi); });
                rPrimary.Margin = new Thickness(6, 0, 0, 0);
                rBtns.Children.Add(rPrimary);
                Button rCancel = MakeBtn("取消", true, null, null, delegate { _detailMode = null; RenderContent(); });
                rCancel.Margin = new Thickness(6, 0, 0, 0);
                rBtns.Children.Add(rCancel);
                sp.Children.Add(rBtns);

                WrapPanel aiRow = new WrapPanel();
                aiRow.Margin = new Thickness(0, 8, 0, 0);
                TextBlock aiLbl = MakeText("或记下并交给：", 11.5, FontWeights.Normal, _subBrush, false);
                aiLbl.VerticalAlignment = VerticalAlignment.Center;
                aiLbl.Margin = new Thickness(0, 0, 6, 0);
                aiRow.Children.Add(aiLbl);
                for (int i = 0; i < _aiKeys.Length; i++)
                {
                    string k = _aiKeys[i];
                    string lbl = _aiLabels[i];
                    Button ab = MakeBtn(lbl, true, null, GetAiAccent(k), delegate { submitReport(k); });
                    ab.Margin = new Thickness(0, 0, 5, 4);
                    aiRow.Children.Add(ab);
                }
                sp.Children.Add(aiRow);
                this.Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(delegate { repBox.Focus(); }));
                box.Child = sp;
                return box;
            }

            if (_detailMode == "edit")
            {
                TextBox editBox = new TextBox();
                editBox.Text = it.Name;
                editBox.Background = _ctlBgBrush;
                editBox.Foreground = _fgBrush;
                editBox.CaretBrush = _fgBrush;
                editBox.BorderBrush = _ctlBorderBrush;
                editBox.Padding = new Thickness(8, 6, 8, 6);
                editBox.Margin = new Thickness(0, 0, 0, 8);
                sp.Children.Add(editBox);

                WrapPanel eBtns = new WrapPanel();
                eBtns.Children.Add(MakeBtn("保存标题", false, HexBrush("#7C5CFC"), null, delegate
                {
                    string n = (editBox.Text ?? "").Trim();
                    if (n.Length == 0) return;
                    RunPythonScript(_cfg.RemPy, "edit", "--plain", it.Id, n);
                    it.Name = n;
                    _detailMode = null;
                    LoadTodos();
                    RenderContent();
                    ShowToast("标题已修改");
                }));
                Button cBtn = MakeBtn("取消", true, null, null, delegate { _detailMode = null; RenderContent(); });
                cBtn.Margin = new Thickness(6, 0, 0, 0);
                eBtns.Children.Add(cBtn);
                sp.Children.Add(eBtns);
                this.Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(delegate { editBox.Focus(); editBox.SelectAll(); }));
                box.Child = sp;
                return box;
            }

            if (_detailMode == "drop")
            {
                TextBox whyBox = new TextBox();
                whyBox.Background = _ctlBgBrush;
                whyBox.Foreground = _fgBrush;
                whyBox.CaretBrush = _fgBrush;
                whyBox.BorderBrush = _ctlBorderBrush;
                whyBox.Padding = new Thickness(8, 6, 8, 6);
                whyBox.Margin = new Thickness(0, 0, 0, 8);
                sp.Children.Add(MakeText("放弃原因（可选，留空直接归档至已完成，可随时恢复）：", 11.5, FontWeights.Normal, _subBrush, false));
                sp.Children.Add(whyBox);

                WrapPanel dBtns = new WrapPanel();
                dBtns.Children.Add(MakeBtn("🗑 确认不做了", false, HexBrush("#E5484D"), null, delegate
                {
                    string why = (whyBox.Text ?? "").Trim();
                    if (why.Length > 0) RunPythonScript(_cfg.RemPy, "drop", "--plain", it.Id, why);
                    else RunPythonScript(_cfg.RemPy, "drop", it.Id);
                    _selected = null;
                    _detailMode = null;
                    LoadTodos();
                    RenderContent();
                    ShowToast("🗑 已归档放弃（可在「已完成」恢复）");
                }));
                Button cBtn = MakeBtn("取消", true, null, null, delegate { _detailMode = null; RenderContent(); });
                cBtn.Margin = new Thickness(6, 0, 0, 0);
                dBtns.Children.Add(cBtn);
                sp.Children.Add(dBtns);
                box.Child = sp;
                return box;
            }

            // Primary action buttons
            WrapPanel btns = new WrapPanel();
            btns.Children.Add(MakeBtn("💬 跟 " + defShort + " 讨论", false, GetAiAccent(defAi), null, delegate
            {
                LaunchAI(defAi, BuildDiscussPrompt(it));
            }));

            Button repBtn = MakeBtn("📝 汇报进展", false, null, null, delegate { _detailMode = "report"; RenderContent(); });
            repBtn.Margin = new Thickness(6, 0, 0, 0);
            btns.Children.Add(repBtn);

            Button okBtn = MakeBtn("✅ 完成", false, null, null, delegate
            {
                RunPythonScript(_cfg.RemPy, "complete", it.Id);
                string doneName = it.Name;
                _selected = null;
                LoadTodos();
                RenderContent();
                ShowToast("✅ 完成：" + doneName);
            });
            okBtn.Margin = new Thickness(6, 0, 0, 0);
            btns.Children.Add(okBtn);

            Button editBtn = MakeBtn("✏️ 改标题", true, null, null, delegate { _detailMode = "edit"; RenderContent(); });
            editBtn.Margin = new Thickness(6, 0, 0, 0);
            btns.Children.Add(editBtn);
            sp.Children.Add(btns);

            // Four AI options strip (Claude preserved + Gemini CLI + Gemini Web + Antigravity)
            WrapPanel aiStrip = new WrapPanel();
            aiStrip.Margin = new Thickness(0, 9, 0, 0);
            TextBlock sLbl = MakeText("直选 AI：", 11.5, FontWeights.Normal, _subBrush, false);
            sLbl.VerticalAlignment = VerticalAlignment.Center;
            sLbl.Margin = new Thickness(0, 0, 4, 0);
            aiStrip.Children.Add(sLbl);

            for (int i = 0; i < _aiKeys.Length; i++)
            {
                string k = _aiKeys[i];
                string lbl = _aiLabels[i];
                Button b = MakeBtn("💬 " + lbl, true, null, GetAiAccent(k), delegate
                {
                    LaunchAI(k, BuildDiscussPrompt(it));
                });
                b.Margin = new Thickness(0, 0, 5, 4);
                aiStrip.Children.Add(b);
            }
            Button cpBtn = MakeBtn("📋 仅复制", true, null, null, delegate { LaunchAI("copy", BuildDiscussPrompt(it)); });
            cpBtn.Margin = new Thickness(0, 0, 5, 4);
            aiStrip.Children.Add(cpBtn);
            sp.Children.Add(aiStrip);

            // Move to other quadrant
            WrapPanel moveRow = new WrapPanel();
            moveRow.Margin = new Thickness(0, 7, 0, 0);
            TextBlock mLbl = MakeText("移到：", 11.5, FontWeights.Normal, _subBrush, false);
            mLbl.VerticalAlignment = VerticalAlignment.Center;
            mLbl.Margin = new Thickness(0, 0, 4, 0);
            moveRow.Children.Add(mLbl);

            string[] allK = new string[] { "重要紧急", "重要不紧急", "紧急不重要", "不重要不紧急", "灵感池" };
            string[] allI = new string[] { "🔴", "🟠", "🟡", "⚪", "💡" };
            string[] allC = new string[] { "#E5484D", "#F5A524", "#E9C46A", "#9BA1A6", "#8E7CC3" };
            for (int i = 0; i < allK.Length; i++)
            {
                if (allK[i] == it.ListName) continue;
                string targetList = allK[i];
                Button mb = MakeBtn(allI[i] + " " + targetList, true, null, HexBrush(allC[i]), delegate
                {
                    RunPythonScript(_cfg.RemPy, "move", "--plain", it.Id, targetList);
                    _selected = null;
                    LoadTodos();
                    RenderContent();
                    ShowToast("已移到「" + targetList + "」");
                });
                mb.Margin = new Thickness(0, 0, 5, 4);
                moveRow.Children.Add(mb);
            }
            sp.Children.Add(moveRow);

            // Due date & Weekly & Drop row
            DockPanel dueRow = new DockPanel();
            dueRow.Margin = new Thickness(0, 7, 0, 0);

            WrapPanel dueLeft = new WrapPanel();
            dueLeft.VerticalAlignment = VerticalAlignment.Center;
            TextBlock dLbl = MakeText("截止：", 11.5, FontWeights.Normal, _subBrush, false);
            dLbl.VerticalAlignment = VerticalAlignment.Center;
            dueLeft.Children.Add(dLbl);

            TextBox dueBox = new TextBox();
            dueBox.Width = 96;
            dueBox.Text = string.IsNullOrEmpty(it.Due) ? DateTime.Now.ToString("yyyy-MM-dd") : IsoDay(it.Due);
            dueBox.Background = _ctlBgBrush;
            dueBox.Foreground = _fgBrush;
            dueBox.CaretBrush = _fgBrush;
            dueBox.BorderBrush = _ctlBorderBrush;
            dueBox.FontSize = 11.5;
            dueBox.Padding = new Thickness(6, 2, 6, 2);
            dueBox.Margin = new Thickness(4, 0, 5, 0);
            dueLeft.Children.Add(dueBox);

            Button setDueBtn = MakeBtn("设截止日", true, null, null, delegate
            {
                string dval = (dueBox.Text ?? "").Trim();
                if (!Regex.IsMatch(dval, @"^\d{4}-\d{2}-\d{2}$"))
                {
                    ShowToast("日期格式请用 YYYY-MM-DD");
                    return;
                }
                RunPythonScript(_cfg.RemPy, "due", it.Id, dval);
                LoadTodos();
                RenderContent();
                ShowToast("截止日已设为 " + dval);
            });
            setDueBtn.Margin = new Thickness(0, 0, 5, 0);
            dueLeft.Children.Add(setDueBtn);

            Button todayDueBtn = MakeBtn("今天", true, null, null, delegate
            {
                string td = DateTime.Now.ToString("yyyy-MM-dd");
                RunPythonScript(_cfg.RemPy, "due", it.Id, td);
                LoadTodos();
                RenderContent();
                ShowToast("已设为今天截止");
            });
            todayDueBtn.Margin = new Thickness(0, 0, 5, 0);
            dueLeft.Children.Add(todayDueBtn);

            if (!string.IsNullOrEmpty(it.Due))
            {
                Button clrDue = MakeBtn("取消截止", true, null, null, delegate
                {
                    RunPythonScript(_cfg.RemPy, "due", it.Id, "none");
                    LoadTodos();
                    RenderContent();
                    ShowToast("已取消截止日");
                });
                clrDue.Margin = new Thickness(0, 0, 5, 0);
                dueLeft.Children.Add(clrDue);
            }

            Button wkBtn = MakeBtn(string.IsNullOrEmpty(it.Weekly) ? "🔁 每周" : ("🔁 " + it.Weekly), true, null, null, delegate
            {
                string dval = Regex.IsMatch((dueBox.Text ?? "").Trim(), @"^\d{4}-\d{2}-\d{2}$") ? dueBox.Text.Trim() : DateTime.Now.ToString("yyyy-MM-dd");
                RunPythonScript(_cfg.RemPy, "weekly", it.Id, dval, "21:00");
                LoadTodos();
                RenderContent();
                ShowToast("已设为每周循环（完成自动顺延 7 天）");
            });
            dueLeft.Children.Add(wkBtn);

            DockPanel.SetDock(dueLeft, Dock.Left);
            dueRow.Children.Add(dueLeft);

            Button dropBtn = MakeBtn("🗑 不做了", true, null, HexBrush("#AAFF6B6B"), delegate
            {
                _detailMode = "drop";
                RenderContent();
            });
            dropBtn.HorizontalAlignment = HorizontalAlignment.Right;
            dueRow.Children.Add(dropBtn);

            sp.Children.Add(dueRow);

            box.Child = sp;
            return box;
        }

        private UIElement BuildDoneView()
        {
            Border panel = new Border();
            panel.Background = _cellBgBrush;
            panel.CornerRadius = new CornerRadius(12);
            panel.Padding = new Thickness(12, 10, 12, 10);

            ScrollViewer sv = new ScrollViewer();
            sv.MaxHeight = 390;
            sv.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;

            StackPanel sp = new StackPanel();
            sp.Children.Add(MakeText(string.Format("最近 30 天已完成 / 放弃：{0} 件 🎉", _doneItems.Count), 13, FontWeights.SemiBold, _fgBrush, true));

            if (_doneItems.Count == 0)
            {
                TextBlock none = MakeText("最近 30 天还没有完成的事项", 12, FontWeights.Normal, _subBrush, true);
                none.Margin = new Thickness(0, 8, 0, 4);
                sp.Children.Add(none);
            }
            else
            {
                foreach (TodoItem it in _doneItems)
                {
                    TodoItem cap = it;
                    bool dropped = Regex.IsMatch(cap.Body ?? "", @"\d{4}-\d{2}-\d{2} 放弃");
                    DockPanel row = new DockPanel();
                    row.Margin = new Thickness(0, 6, 0, 0);

                    Button undoBtn = MakeBtn("↩ 恢复", true, null, null, delegate
                    {
                        RunPythonScript(_cfg.RemPy, "undo", cap.Id);
                        LoadDone();
                        LoadTodos();
                        RenderContent();
                        ShowToast("↩ 已恢复到「" + cap.ListName + "」");
                    });
                    DockPanel.SetDock(undoBtn, Dock.Right);
                    row.Children.Add(undoBtn);

                    TextBlock title = MakeText(string.Format("[{0}] {1}{2}", cap.ListName, cap.Name, dropped ? "（放弃）" : ""), 12.5, FontWeights.Normal, _subBrush, true);
                    title.TextDecorations = TextDecorations.Strikethrough;
                    title.TextTrimming = TextTrimming.CharacterEllipsis;
                    title.VerticalAlignment = VerticalAlignment.Center;
                    if (!string.IsNullOrEmpty(cap.Body)) title.ToolTip = cap.Body;
                    row.Children.Add(title);

                    sp.Children.Add(row);
                }
            }
            sv.Content = sp;
            panel.Child = sv;
            return panel;
        }

        private UIElement BuildWechatView()
        {
            Border panel = new Border();
            panel.Background = _cellBgBrush;
            panel.CornerRadius = new CornerRadius(12);
            panel.Padding = new Thickness(12, 10, 12, 10);

            StackPanel sp = new StackPanel();

            WrapPanel top = new WrapPanel();
            top.Margin = new Thickness(0, 0, 0, 8);
            TextBlock badge = MakeText(string.Format("🛡 合规本地归档只读（{0} 会话 · {1} 条消息）", _wxChatCount, _wxMsgCount), 12, FontWeights.SemiBold, _fgBrush, true);
            badge.VerticalAlignment = VerticalAlignment.Center;
            badge.Margin = new Thickness(0, 0, 8, 4);
            top.Children.Add(badge);

            Button openImp = MakeBtn("📂 导入目录", true, null, null, delegate
            {
                string dir = Path.Combine(_cfg.VaultRoot, @"01_关系库\微信导入");
                if (Directory.Exists(dir)) Process.Start("explorer.exe", QuoteArg(dir));
            });
            openImp.Margin = new Thickness(0, 0, 5, 4);
            top.Children.Add(openImp);

            Button openShot = MakeBtn("🖼 截图档案", true, null, null, delegate
            {
                string dir = Path.Combine(_cfg.VaultRoot, @"02_专题库\Wechat\客户聊天记录");
                if (Directory.Exists(dir)) Process.Start("explorer.exe", QuoteArg(dir));
            });
            openShot.Margin = new Thickness(0, 0, 5, 4);
            top.Children.Add(openShot);

            Button promBtn = MakeBtn("📌 扫承诺线索", true, _wxSubMode == "promises" ? HexBrush("#2A9D8F") : null, null, delegate { ScanWxPromises(); });
            promBtn.Margin = new Thickness(0, 0, 5, 4);
            top.Children.Add(promBtn);

            Button sesBtn = MakeBtn("会话列表", true, _wxSubMode == "sessions" ? HexBrush("#7C5CFC") : null, null, delegate
            {
                _wxSubMode = "sessions";
                LoadWxSessions();
                RenderContent();
            });
            sesBtn.Margin = new Thickness(0, 0, 5, 4);
            top.Children.Add(sesBtn);

            string defAi = _cfg.DefaultAi;
            Button syncAll = MakeBtn("🤖 同步全部 → " + GetAiShortName(defAi), true, GetAiAccent(defAi), null, delegate
            {
                LaunchAI(defAi, BuildWxPrompt(null));
            });
            syncAll.Margin = new Thickness(0, 0, 0, 4);
            top.Children.Add(syncAll);
            sp.Children.Add(top);

            // Search bar
            Grid sg = new Grid();
            sg.Margin = new Thickness(0, 0, 0, 8);
            sg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            sg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            TextBox sBox = new TextBox();
            sBox.Text = _wxSearchText;
            sBox.Background = _ctlBgBrush;
            sBox.Foreground = _fgBrush;
            sBox.CaretBrush = _fgBrush;
            sBox.BorderBrush = _ctlBorderBrush;
            sBox.Padding = new Thickness(8, 4, 8, 4);
            AttachImeSafeEnter(sBox, delegate { SearchWx(sBox.Text); });
            Grid.SetColumn(sBox, 0);
            sg.Children.Add(sBox);

            Button sBtn = MakeBtn("🔍 搜索报价/关键词", true, null, null, delegate { SearchWx(sBox.Text); });
            sBtn.Margin = new Thickness(6, 0, 0, 0);
            Grid.SetColumn(sBtn, 1);
            sg.Children.Add(sBtn);
            sp.Children.Add(sg);

            ScrollViewer sv = new ScrollViewer();
            sv.MaxHeight = 290;
            sv.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            StackPanel list = new StackPanel();

            if (_wxSubMode == "sessions")
            {
                if (_wxSessions.Count == 0)
                {
                    list.Children.Add(MakeText("暂无归档文件。点「导入目录」放入复制的聊天 .txt，或把截图发给 AI。", 12, FontWeights.Normal, _subBrush, true));
                }
                else
                {
                    foreach (WxSessionItem s in _wxSessions)
                    {
                        WxSessionItem cap = s;
                        Border c = new Border();
                        c.Background = _ctlBgBrush;
                        c.BorderBrush = _cardBorderBrush;
                        c.BorderThickness = new Thickness(1);
                        c.CornerRadius = new CornerRadius(9);
                        c.Padding = new Thickness(9, 7, 9, 7);
                        c.Margin = new Thickness(0, 0, 0, 6);

                        StackPanel cs = new StackPanel();
                        cs.Children.Add(MakeText(string.Format("{0} {1}（{2} 条 · {3}）", cap.ChatType == "group" ? "👥" : "👤", cap.Title, cap.MessageCount, cap.LastTime), 12.5, FontWeights.SemiBold, _fgBrush, false));
                        WrapPanel wbs = new WrapPanel();
                        wbs.Margin = new Thickness(0, 5, 0, 0);
                        for (int i = 0; i < _aiKeys.Length; i++)
                        {
                            string ak = _aiKeys[i];
                            string al = _aiLabels[i];
                            Button ab = MakeBtn("同步/草稿 → " + al, true, ak == defAi ? GetAiAccent(ak) : null, GetAiAccent(ak), delegate
                            {
                                LaunchAI(ak, BuildWxPrompt(cap.Name));
                            });
                            ab.Margin = new Thickness(0, 0, 5, 3);
                            wbs.Children.Add(ab);
                        }
                        cs.Children.Add(wbs);
                        c.Child = cs;
                        list.Children.Add(c);
                    }
                }
            }
            else
            {
                List<WxHitItem> hits = _wxHits ?? new List<WxHitItem>();
                if (hits.Count == 0)
                {
                    list.Children.Add(MakeText("没有找到匹配记录", 12, FontWeights.Normal, _subBrush, true));
                }
                else
                {
                    foreach (WxHitItem h in hits)
                    {
                        WxHitItem cap = h;
                        Border c = new Border();
                        c.Background = _ctlBgBrush;
                        c.BorderBrush = _cardBorderBrush;
                        c.BorderThickness = new Thickness(1);
                        c.CornerRadius = new CornerRadius(9);
                        c.Padding = new Thickness(9, 7, 9, 7);
                        c.Margin = new Thickness(0, 0, 0, 6);

                        StackPanel cs = new StackPanel();
                        cs.Children.Add(MakeText(string.Format("{0} · {1}（{2}）", cap.ChatName, cap.Sender, cap.Time), 11.5, FontWeights.SemiBold, _subBrush, false));
                        TextBlock ct = MakeText(cap.Content, 12.3, FontWeights.Normal, _fgBrush, false);
                        ct.TextWrapping = TextWrapping.Wrap;
                        ct.Margin = new Thickness(0, 3, 0, 5);
                        cs.Children.Add(ct);

                        Button toTodo = MakeBtn("＋ 转为重要不紧急待办", true, null, null, delegate
                        {
                            string shortTxt = cap.Content.Length > 34 ? cap.Content.Substring(0, 34) + "…" : cap.Content;
                            RunPythonScript(_cfg.RemPy, "add", "--plain", "重要不紧急", string.Format("[微信跟进] {0}：{1}", cap.ChatName, shortTxt));
                            LoadTodos();
                            ShowToast("已转为「重要不紧急」待办");
                        });
                        toTodo.HorizontalAlignment = HorizontalAlignment.Left;
                        cs.Children.Add(toTodo);
                        c.Child = cs;
                        list.Children.Add(c);
                    }
                }
            }

            sv.Content = list;
            sp.Children.Add(sv);
            panel.Child = sp;
            return panel;
        }
    }
}
