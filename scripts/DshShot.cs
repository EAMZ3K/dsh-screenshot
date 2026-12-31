// dsh-screenshot native engine: hide the foreground window, freeze the screen,
// let the user drag a rectangle, restore the window, save the crop as PNG.
// Compiled on demand by scripts/snip.ps1 (Add-Type), so it must stay
// C# 5-compatible (no string interpolation, no expression-bodied members).

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

public static class DshShot
{
    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]
    private static extern IntPtr GetAncestor(IntPtr hWnd, uint gaFlags);
    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")]
    private static extern bool IsWindow(IntPtr hWnd);
    [DllImport("user32.dll")]
    private static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")]
    private static extern bool SetProcessDpiAwarenessContext(IntPtr ctx);
    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowTextLength(IntPtr hWnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr hWnd, System.Text.StringBuilder text, int count);
    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    private const int SW_HIDE = 0;
    private const int SW_RESTORE = 9;
    private const uint GA_ROOT = 2;
    private static readonly string[] ExcludedProcesses = { "powershell", "pwsh", "cmd", "conhost", "WindowsTerminal", "wezterm-gui" };

    /// <summary>Outcome of one capture attempt; serialized by RunJson.</summary>
    public sealed class Outcome
    {
        public bool ok;
        public string path = "";
        public string reason = "";
        public string message = "";
        public int width;
        public int height;
    }

    /// <summary>Run one capture and answer a single-line JSON document.</summary>
    public static string RunJson(string outPath, int timeoutSeconds, string targetFile, string autoSelect, string titleFragment, bool hideWindow)
    {
        Outcome outcome = Run(outPath, timeoutSeconds, targetFile, autoSelect, titleFragment, hideWindow);
        return "{"
            + "\"ok\":" + (outcome.ok ? "true" : "false")
            + ",\"path\":" + Quote(outcome.path)
            + ",\"reason\":" + Quote(outcome.reason)
            + ",\"message\":" + Quote(outcome.message)
            + ",\"width\":" + outcome.width
            + ",\"height\":" + outcome.height
            + "}";
    }

    private static Outcome Run(string outPath, int timeoutSeconds, string targetFile, string autoSelect, string titleFragment, bool hideWindow)
    {
        Outcome outcome = new Outcome();
        try { SetProcessDpiAwarenessContext(new IntPtr(-4)); }
        catch { try { SetProcessDPIAware(); } catch { } }

        // The window to hide is the page's own browser window. The caller passes
        // its document title because the foreground window at spawn time can be a
        // console that the launcher briefly owned. Without hiding there is no
        // window to find at all: the frozen frame simply keeps what is on screen.
        IntPtr target = IntPtr.Zero;
        if (hideWindow)
        {
            target = FindByTitle(titleFragment);
            if (target == IntPtr.Zero) target = GetAncestor(GetForegroundWindow(), GA_ROOT);
            if (target == IntPtr.Zero || !IsWindow(target))
            {
                outcome.reason = "failed";
                outcome.message = "no window to hide";
                return outcome;
            }
            if (targetFile != null && targetFile.Length > 0)
            {
                try { File.WriteAllText(targetFile, target.ToInt64().ToString()); } catch { }
            }
        }

        try
        {
            if (hideWindow)
            {
                ShowWindow(target, SW_HIDE);
                // The compositor needs a beat before the window is really gone.
                System.Threading.Thread.Sleep(180);
                if (IsWindowVisible(target))
                {
                    outcome.reason = "failed";
                    outcome.message = "could not hide the source window";
                    return outcome;
                }
            }
            else
            {
                // The veil covers the whole screen anyway; this only lets the
                // click's own repaint settle so the frozen frame has no hover state.
                System.Threading.Thread.Sleep(140);
            }

            Rectangle virtualScreen = SystemInformation.VirtualScreen;
            using (Bitmap frozen = new Bitmap(virtualScreen.Width, virtualScreen.Height, PixelFormat.Format32bppPArgb))
            {
                using (Graphics g = Graphics.FromImage(frozen))
                {
                    g.CopyFromScreen(virtualScreen.X, virtualScreen.Y, 0, 0, frozen.Size, CopyPixelOperation.SourceCopy);
                }

                Rectangle selection = Rectangle.Empty;
                Bitmap composed = null;
                if (autoSelect != null && autoSelect.Length > 0)
                {
                    selection = ParseRectangle(autoSelect);
                    if (selection.Width < 1 || selection.Height < 1)
                    {
                        outcome.reason = "failed";
                        outcome.message = "autoSelect is not x,y,w,h";
                        return outcome;
                    }
                }
                else
                {
                    Application.EnableVisualStyles();
                    using (Selector selector = new Selector(frozen, virtualScreen, timeoutSeconds))
                    {
                        Application.Run(selector);
                        if (selector.Cancelled || selector.Result == null)
                        {
                            outcome.reason = "cancelled";
                            return outcome;
                        }
                        // The selector composites annotations itself, so the crop
                        // it hands back is already the final pixels.
                        composed = selector.Result;
                    }
                }

                Bitmap output = composed;
                if (output == null)
                {
                    Rectangle safe = Rectangle.Intersect(selection, new Rectangle(0, 0, frozen.Width, frozen.Height));
                    if (safe.Width < 1 || safe.Height < 1)
                    {
                        outcome.reason = "cancelled";
                        return outcome;
                    }
                    output = new Bitmap(safe.Width, safe.Height, PixelFormat.Format32bppPArgb);
                    using (Graphics g = Graphics.FromImage(output))
                    {
                        g.DrawImage(frozen, new Rectangle(0, 0, safe.Width, safe.Height), safe, GraphicsUnit.Pixel);
                    }
                }

                try
                {
                    string directory = Path.GetDirectoryName(outPath);
                    if (directory != null && directory.Length > 0) Directory.CreateDirectory(directory);
                    output.Save(outPath, ImageFormat.Png);

                    outcome.ok = true;
                    outcome.path = outPath;
                    outcome.width = output.Width;
                    outcome.height = output.Height;
                }
                finally
                {
                    output.Dispose();
                }

                return outcome;
            }
        }
        catch (Exception error)
        {
            outcome.ok = false;
            outcome.reason = "failed";
            outcome.message = error.GetType().Name + ": " + error.Message;
            return outcome;
        }
        finally
        {
            // Whatever happened above, a window we hid must come back. Without
            // hiding there is nothing to restore, and the target stays zero.
            if (hideWindow && target != IntPtr.Zero)
            {
                ShowWindow(target, SW_RESTORE);
                SetForegroundWindow(target);
            }
        }
    }

    /// <summary>
    /// Locate the visible top-level browser window whose caption contains the
    /// page title. Consoles owned by this launch are skipped, so a briefly
    /// focused helper process cannot become the hidden window.
    /// </summary>
    private static IntPtr FindByTitle(string fragment)
    {
        if (fragment == null || fragment.Trim().Length < 4) return IntPtr.Zero;
        string needle = fragment.Trim();
        IntPtr found = IntPtr.Zero;

        EnumWindows(delegate(IntPtr hWnd, IntPtr lParam)
        {
            if (!IsWindowVisible(hWnd)) return true;
            if (GetWindowTextLength(hWnd) == 0) return true;

            uint pid;
            GetWindowThreadProcessId(hWnd, out pid);
            string processName = "";
            try { processName = System.Diagnostics.Process.GetProcessById((int)pid).ProcessName; }
            catch { }
            foreach (string excluded in ExcludedProcesses)
            {
                if (string.Equals(processName, excluded, StringComparison.OrdinalIgnoreCase)) return true;
            }

            System.Text.StringBuilder caption = new System.Text.StringBuilder(GetWindowTextLength(hWnd) + 2);
            GetWindowText(hWnd, caption, caption.Capacity);
            if (caption.ToString().IndexOf(needle, StringComparison.Ordinal) < 0) return true;

            found = hWnd;
            return false;
        }, IntPtr.Zero);

        return found;
    }

    private static Rectangle ParseRectangle(string spec)
    {
        string[] parts = spec.Split(',');
        if (parts.Length != 4) return Rectangle.Empty;
        int x, y, w, hgt;
        if (!int.TryParse(parts[0].Trim(), out x)) return Rectangle.Empty;
        if (!int.TryParse(parts[1].Trim(), out y)) return Rectangle.Empty;
        if (!int.TryParse(parts[2].Trim(), out w)) return Rectangle.Empty;
        if (!int.TryParse(parts[3].Trim(), out hgt)) return Rectangle.Empty;
        return new Rectangle(x, y, w, hgt);
    }

    private static string Quote(string value)
    {
        if (value == null) return "null";
        System.Text.StringBuilder sb = new System.Text.StringBuilder("\"");
        foreach (char c in value)
        {
            switch (c)
            {
                case '"': sb.Append("\\\""); break;
                case '\\': sb.Append("\\\\"); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
                default:
                    if (c < ' ') sb.Append("\\u").Append(((int)c).ToString("x4"));
                    else sb.Append(c);
                    break;
            }
        }
        return sb.Append('"').ToString();
    }


    /// <summary>
    /// Full-screen selection overlay in the spirit of a chat client's screenshot
    /// tool: drag a region, then annotate it in place with rectangles, ellipses,
    /// arrows, freehand strokes and text, and confirm with the toolbar's tick.
    /// The marks are composited into the returned bitmap, so callers only ever
    /// save finished pixels.
    /// </summary>
    public sealed class Selector : Form
    {
        private const int ToolRect = 0;
        private const int ToolEllipse = 1;
        private const int ToolArrow = 2;
        private const int ToolPen = 3;
        private const int ToolText = 4;
        private const int ToolMove = 5;
        private const int ButtonSize = 28;
        private const int ButtonGap = 4;
        private const int SwatchSize = 20;
        private const int SwatchGap = 4;
        private const int GroupGap = 12;
        private const int BarHeight = 28;
        private const int ToolCount = 6;
        private const int SwatchCount = 5;
        private const int ActionCount = 3;

        private readonly Bitmap frozen;
        private readonly Timer clock;
        private readonly int timeoutSeconds;
        private readonly List<Annotation> annotations = new List<Annotation>();
        private readonly List<Control> barControls = new List<Control>();
        private readonly Button[] toolButtons = new Button[ToolCount];
        private readonly Button[] colorButtons = new Button[SwatchCount];
        private readonly Button undoButton;
        private readonly Button cancelButton;
        private readonly Button confirmButton;
        private readonly ToolTip tooltips = new ToolTip();
        private DateTime started = DateTime.UtcNow;

        private Point press;
        private bool dragging;
        private bool editing;
        private bool annotating;
        private Annotation pending;
        private int tool = ToolRect;
        private int colorIndex = 0;
        private TextBox activeText;
        private int selectedIndex = -1;
        private bool movingAnnotation;
        private Point moveStart;
        private Annotation moveOrigin;

        public bool Cancelled = true;
        public Rectangle Selection = Rectangle.Empty;
        /// <summary>Finished crop with annotations, or null when nothing was captured.</summary>
        public Bitmap Result;

        private static readonly Font LabelFont = new Font("Microsoft YaHei UI", 9f, FontStyle.Regular, GraphicsUnit.Point);
        private static readonly Font GlyphFont = new Font("Segoe UI Symbol", 11f, FontStyle.Regular, GraphicsUnit.Point);
        private static readonly Font TextFont = new Font("Microsoft YaHei UI", 15f, FontStyle.Regular, GraphicsUnit.Point);
        private static readonly Brush Veil = new SolidBrush(Color.FromArgb(110, 0, 0, 0));
        private static readonly Color[] Palette = new Color[]
        {
            Color.FromArgb(232, 62, 62),
            Color.FromArgb(245, 166, 35),
            Color.FromArgb(45, 190, 96),
            Color.FromArgb(47, 111, 235),
            Color.White,
        };
        private static readonly Color ActiveBackground = Color.FromArgb(232, 240, 255);
        private static readonly Color Accent = Color.FromArgb(47, 111, 235);
        private static readonly Color IdleBorder = Color.FromArgb(206, 206, 206);
        private static readonly Color InkDark = Color.FromArgb(32, 32, 32);

        /// <summary>One drawn mark, in the overlay's own coordinates.</summary>
        private sealed class Annotation
        {
            public int Kind;
            public Point From;
            public Point To;
            public Color Color;
            public float Width;
            public List<Point> Points;
            public string Text;
        }

        public Selector(Bitmap frozen, Rectangle screen, int timeoutSeconds)
        {
            this.frozen = frozen;
            this.timeoutSeconds = timeoutSeconds;

            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            Bounds = screen;
            TopMost = true;
            ShowInTaskbar = false;
            Cursor = Cursors.Cross;
            DoubleBuffered = true;
            BackColor = Color.Black;
            KeyPreview = true;
            Text = "截图选区";

            string[] toolGlyphs = { "\u25AD", "\u25EF", "\u2197", "\u270E", "T", "\u2725" };
            string[] toolNames = { "tool-rect", "tool-ellipse", "tool-arrow", "tool-pen", "tool-text", "tool-move" };
            string[] toolTips = { "矩形", "椭圆 / 画圈", "箭头", "画笔", "文字：点击选区输入，Enter 完成", "移动：选择后拖动已画的图形或文字" };
            for (int i = 0; i < ToolCount; i += 1)
            {
                int index = i;
                Button button = AddBarButton(toolNames[i], toolGlyphs[i], toolTips[i], ButtonSize, delegate { PickTool(index); });
                if (index == ToolText) button.Font = new Font("Segoe UI", 10.5f, FontStyle.Bold, GraphicsUnit.Point);
                toolButtons[index] = button;
            }

            string[] colorNames = { "color-red", "color-amber", "color-green", "color-blue", "color-white" };
            string[] colorTips = { "红色", "橙黄色", "绿色", "蓝色", "白色" };
            for (int i = 0; i < SwatchCount; i += 1)
            {
                int index = i;
                Button swatch = AddBarButton(colorNames[i], "", colorTips[i] + "（标注颜色）", SwatchSize, delegate { PickColor(index); });
                swatch.BackColor = Palette[index];
                swatch.FlatAppearance.MouseOverBackColor = Palette[index];
                swatch.FlatAppearance.MouseDownBackColor = Palette[index];
                colorButtons[index] = swatch;
            }

            undoButton = AddBarButton("action-undo", "\u21B6", "撤销 (Ctrl+Z)", ButtonSize, delegate { Undo(); Focus(); });
            cancelButton = AddBarButton("action-cancel", "\u2715", "取消 (Esc)", ButtonSize, delegate { Cancel(); });
            confirmButton = AddBarButton("action-confirm", "\u2713", "确认 (Enter)", ButtonSize, delegate { Confirm(); });
            RefreshToolbar();

            clock = new Timer();
            clock.Interval = 250;
            clock.Tick += OnTick;
            clock.Start();
        }

        private Button AddBarButton(string name, string glyph, string tip, int size, EventHandler onClick)
        {
            Button button = new Button();
            button.Name = name;
            button.Text = glyph;
            button.Font = GlyphFont;
            button.Size = new Size(size, size);
            button.FlatStyle = FlatStyle.Flat;
            button.UseVisualStyleBackColor = false;
            button.FlatAppearance.BorderSize = 1;
            button.FlatAppearance.BorderColor = IdleBorder;
            button.FlatAppearance.MouseOverBackColor = Color.FromArgb(243, 244, 246);
            button.FlatAppearance.MouseDownBackColor = Color.FromArgb(225, 228, 233);
            button.BackColor = Color.White;
            button.ForeColor = InkDark;
            button.TabStop = false;
            button.Cursor = Cursors.Hand;
            button.Visible = false;
            tooltips.SetToolTip(button, tip);
            button.Click += onClick;
            barControls.Add(button);
            Controls.Add(button);
            return button;
        }

        /// <summary>Paint the active tool / colour so the state is visible on the bar.</summary>
        private void RefreshToolbar()
        {
            for (int i = 0; i < ToolCount; i += 1)
            {
                Button button = toolButtons[i];
                bool active = i == tool;
                button.BackColor = active ? ActiveBackground : Color.White;
                button.ForeColor = active ? Accent : InkDark;
                button.FlatAppearance.BorderColor = active ? Accent : IdleBorder;
                button.FlatAppearance.MouseOverBackColor = active ? ActiveBackground : Color.FromArgb(243, 244, 246);
            }
            for (int i = 0; i < SwatchCount; i += 1)
            {
                Button swatch = colorButtons[i];
                bool active = i == colorIndex;
                swatch.FlatAppearance.BorderSize = active ? 2 : 1;
                swatch.FlatAppearance.BorderColor = active ? Color.FromArgb(24, 24, 24) : Color.FromArgb(170, 170, 170);
            }
        }

        private void PickTool(int index)
        {
            if (activeText != null) CommitText();
            tool = index;
            if (tool != ToolMove)
            {
                selectedIndex = -1;
                movingAnnotation = false;
                moveOrigin = null;
            }
            Cursor = tool == ToolMove ? Cursors.Default : Cursors.Cross;
            RefreshToolbar();
            Focus();
            Invalidate();
        }

        private void PickColor(int index)
        {
            colorIndex = index;
            RefreshToolbar();
            Focus();
        }

        private void OnTick(object sender, EventArgs e)
        {
            if ((DateTime.UtcNow - started).TotalSeconds > timeoutSeconds)
            {
                Cancel();
            }
        }

        private void Cancel()
        {
            Cancelled = true;
            Close();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Activate();
            Focus();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (activeText != null)
            {
                if (keyData == Keys.Escape)
                {
                    CancelText();
                    return true;
                }
                if (keyData == Keys.Enter)
                {
                    CommitText();
                    return true;
                }
                // Everything else (including Ctrl+Z while typing) belongs to the text box.
                return base.ProcessCmdKey(ref msg, keyData);
            }
            if (keyData == Keys.Escape)
            {
                Cancel();
                return true;
            }
            if (editing && (keyData == Keys.Enter || keyData == Keys.Return))
            {
                Confirm();
                return true;
            }
            if (editing && keyData == (Keys.Control | Keys.Z))
            {
                Undo();
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        /// <summary>Reveal the toolbar once a region is worth editing.</summary>
        private void EnterEditing()
        {
            editing = true;
            LayoutToolbar();
            foreach (Control control in barControls) control.Visible = true;
            Invalidate();
        }

        private void LayoutToolbar()
        {
            int toolWidth = ToolCount * ButtonSize + (ToolCount - 1) * ButtonGap;
            int swatchWidth = SwatchCount * SwatchSize + (SwatchCount - 1) * SwatchGap;
            int actionWidth = ActionCount * ButtonSize + (ActionCount - 1) * ButtonGap;
            int total = toolWidth + GroupGap + swatchWidth + GroupGap + actionWidth;

            int maxX = Math.Max(8, ClientSize.Width - 8 - total);
            int x = Selection.Right - total;
            if (x < 8) x = 8;
            if (x > maxX) x = maxX;

            int y = Selection.Bottom + 10;
            if (y + BarHeight > ClientSize.Height - 8) y = Selection.Top - 10 - BarHeight;
            if (y < 8) y = Math.Max(8, Selection.Bottom - 10 - BarHeight);

            int cx = x;
            for (int i = 0; i < ToolCount; i += 1)
            {
                toolButtons[i].Location = new Point(cx, y);
                cx += ButtonSize + ButtonGap;
            }
            cx += GroupGap - ButtonGap;
            int swatchY = y + (ButtonSize - SwatchSize) / 2;
            for (int i = 0; i < SwatchCount; i += 1)
            {
                colorButtons[i].Location = new Point(cx, swatchY);
                cx += SwatchSize + SwatchGap;
            }
            cx += GroupGap - SwatchGap;
            undoButton.Location = new Point(cx, y);
            cx += ButtonSize + ButtonGap;
            cancelButton.Location = new Point(cx, y);
            cx += ButtonSize + ButtonGap;
            confirmButton.Location = new Point(cx, y);
        }

        private void Undo()
        {
            if (activeText != null) CommitText();
            if (annotations.Count == 0) return;
            int removed = annotations.Count - 1;
            annotations.RemoveAt(removed);
            if (selectedIndex == removed)
            {
                selectedIndex = -1;
                movingAnnotation = false;
                moveOrigin = null;
            }
            else if (selectedIndex > removed)
            {
                selectedIndex -= 1;
            }
            Invalidate();
        }

        // ---- selecting and moving existing marks ---------------------------------

        private static Annotation CloneAnnotation(Annotation source)
        {
            Annotation copy = new Annotation();
            copy.Kind = source.Kind;
            copy.From = source.From;
            copy.To = source.To;
            copy.Color = source.Color;
            copy.Width = source.Width;
            copy.Text = source.Text;
            if (source.Points != null) copy.Points = new List<Point>(source.Points);
            return copy;
        }

        private static void GetArrowHead(Annotation mark, out PointF left, out PointF right)
        {
            double angle = Math.Atan2(mark.To.Y - mark.From.Y, mark.To.X - mark.From.X);
            double headLength = 15.0;
            double spread = 0.46;
            left = new PointF(
                (float)(mark.To.X - headLength * Math.Cos(angle - spread)),
                (float)(mark.To.Y - headLength * Math.Sin(angle - spread)));
            right = new PointF(
                (float)(mark.To.X - headLength * Math.Cos(angle + spread)),
                (float)(mark.To.Y - headLength * Math.Sin(angle + spread)));
        }

        /// <summary>Inclusive pixel bounds of one mark, including its stroke width.</summary>
        private static Rectangle MeasureAnnotation(Annotation mark)
        {
            if (mark == null) return Rectangle.Empty;
            if (mark.Kind == ToolText)
            {
                Size measured = TextRenderer.MeasureText(mark.Text ?? string.Empty, TextFont);
                return new Rectangle(mark.From.X, mark.From.Y, Math.Max(1, measured.Width), Math.Max(1, measured.Height));
            }

            double minX;
            double minY;
            double maxX;
            double maxY;
            if (mark.Kind == ToolPen)
            {
                if (mark.Points == null || mark.Points.Count == 0) return Rectangle.Empty;
                minX = maxX = mark.Points[0].X;
                minY = maxY = mark.Points[0].Y;
                for (int i = 1; i < mark.Points.Count; i += 1)
                {
                    Point point = mark.Points[i];
                    if (point.X < minX) minX = point.X;
                    if (point.X > maxX) maxX = point.X;
                    if (point.Y < minY) minY = point.Y;
                    if (point.Y > maxY) maxY = point.Y;
                }
            }
            else
            {
                minX = Math.Min(mark.From.X, mark.To.X);
                minY = Math.Min(mark.From.Y, mark.To.Y);
                maxX = Math.Max(mark.From.X, mark.To.X);
                maxY = Math.Max(mark.From.Y, mark.To.Y);
                if (mark.Kind == ToolArrow)
                {
                    PointF left;
                    PointF right;
                    GetArrowHead(mark, out left, out right);
                    minX = Math.Min(minX, Math.Min(left.X, right.X));
                    minY = Math.Min(minY, Math.Min(left.Y, right.Y));
                    maxX = Math.Max(maxX, Math.Max(left.X, right.X));
                    maxY = Math.Max(maxY, Math.Max(left.Y, right.Y));
                }
            }

            int pad = (int)Math.Ceiling(mark.Width / 2f) + 1;
            int leftEdge = (int)Math.Floor(minX) - pad;
            int topEdge = (int)Math.Floor(minY) - pad;
            int rightEdge = (int)Math.Ceiling(maxX) + pad;
            int bottomEdge = (int)Math.Ceiling(maxY) + pad;
            return new Rectangle(leftEdge, topEdge, Math.Max(1, rightEdge - leftEdge + 1), Math.Max(1, bottomEdge - topEdge + 1));
        }

        private static double DistanceToSegment(Point point, Point a, Point b)
        {
            double dx = b.X - a.X;
            double dy = b.Y - a.Y;
            double lengthSquared = dx * dx + dy * dy;
            if (lengthSquared < 0.0001)
            {
                return Math.Sqrt((double)(point.X - a.X) * (point.X - a.X) + (double)(point.Y - a.Y) * (point.Y - a.Y));
            }
            double along = ((point.X - a.X) * dx + (point.Y - a.Y) * dy) / lengthSquared;
            if (along < 0.0) along = 0.0;
            if (along > 1.0) along = 1.0;
            double nearestX = a.X + along * dx;
            double nearestY = a.Y + along * dy;
            double nearDx = point.X - nearestX;
            double nearDy = point.Y - nearestY;
            return Math.Sqrt(nearDx * nearDx + nearDy * nearDy);
        }

        /// <summary>True when the pointer touches this mark's outline/text, or (second pass) a shape's interior.</summary>
        private static bool HitAnnotation(Annotation mark, Point point, bool interiorPass)
        {
            if (mark.Kind == ToolText)
            {
                if (interiorPass) return false;
                Rectangle textBox = Rectangle.Inflate(MeasureAnnotation(mark), 4, 4);
                return textBox.Contains(point);
            }

            if (mark.Kind == ToolRect)
            {
                Rectangle box = Normalize(mark.From, mark.To);
                if (box.Width < 1 || box.Height < 1) return false;
                if (interiorPass) return box.Contains(point);
                double tol = Math.Max(6.0, mark.Width / 2.0 + 3.0);
                if (point.X < box.Left - tol || point.X > box.Right + tol || point.Y < box.Top - tol || point.Y > box.Bottom + tol) return false;
                Point topLeft = new Point(box.Left, box.Top);
                Point topRight = new Point(box.Right, box.Top);
                Point bottomRight = new Point(box.Right, box.Bottom);
                Point bottomLeft = new Point(box.Left, box.Bottom);
                return DistanceToSegment(point, topLeft, topRight) <= tol
                    || DistanceToSegment(point, topRight, bottomRight) <= tol
                    || DistanceToSegment(point, bottomRight, bottomLeft) <= tol
                    || DistanceToSegment(point, bottomLeft, topLeft) <= tol;
            }

            if (mark.Kind == ToolEllipse)
            {
                Rectangle box = Normalize(mark.From, mark.To);
                if (box.Width < 1 || box.Height < 1) return false;
                double rx = box.Width / 2.0;
                double ry = box.Height / 2.0;
                double dx = point.X - (box.Left + rx);
                double dy = point.Y - (box.Top + ry);
                double radius = Math.Sqrt(dx * dx / (rx * rx) + dy * dy / (ry * ry));
                if (interiorPass) return radius <= 1.0;
                double tol = Math.Max(6.0, mark.Width / 2.0 + 3.0);
                if (radius < 0.0001) return tol >= Math.Min(rx, ry);
                double boundaryDx = dx / radius;
                double boundaryDy = dy / radius;
                double gapX = dx - boundaryDx;
                double gapY = dy - boundaryDy;
                return Math.Sqrt(gapX * gapX + gapY * gapY) <= tol;
            }

            if (interiorPass) return false;
            double strokeTol = Math.Max(5.5, mark.Width / 2.0 + 4.0);
            if (mark.Kind == ToolArrow)
            {
                if (DistanceToSegment(point, mark.From, mark.To) <= strokeTol) return true;
                PointF left;
                PointF right;
                GetArrowHead(mark, out left, out right);
                return DistanceToSegment(point, mark.To, Point.Round(left)) <= strokeTol
                    || DistanceToSegment(point, mark.To, Point.Round(right)) <= strokeTol;
            }
            if (mark.Points == null || mark.Points.Count < 2) return false;
            for (int i = 1; i < mark.Points.Count; i += 1)
            {
                if (DistanceToSegment(point, mark.Points[i - 1], mark.Points[i]) <= strokeTol) return true;
            }
            return false;
        }

        /// <summary>Topmost mark at the point. Visible strokes/text win over transparent interiors.</summary>
        private int HitTestAnnotation(Point point)
        {
            for (int i = annotations.Count - 1; i >= 0; i -= 1)
            {
                if (HitAnnotation(annotations[i], point, false)) return i;
            }
            for (int i = annotations.Count - 1; i >= 0; i -= 1)
            {
                if (HitAnnotation(annotations[i], point, true)) return i;
            }
            return -1;
        }

        private void MoveSelectedAnnotation(Point target)
        {
            if (!movingAnnotation || moveOrigin == null || selectedIndex < 0 || selectedIndex >= annotations.Count) return;
            Rectangle bounds = MeasureAnnotation(moveOrigin);
            int dx = target.X - moveStart.X;
            int dy = target.Y - moveStart.Y;
            int minDx = Selection.Left - bounds.Left;
            int maxDx = Selection.Right - bounds.Right;
            int minDy = Selection.Top - bounds.Top;
            int maxDy = Selection.Bottom - bounds.Bottom;
            if (minDx > maxDx) dx = 0;
            else dx = Math.Max(minDx, Math.Min(maxDx, dx));
            if (minDy > maxDy) dy = 0;
            else dy = Math.Max(minDy, Math.Min(maxDy, dy));
            Annotation mark = annotations[selectedIndex];
            mark.From = new Point(moveOrigin.From.X + dx, moveOrigin.From.Y + dy);
            mark.To = new Point(moveOrigin.To.X + dx, moveOrigin.To.Y + dy);
            if (moveOrigin.Points != null)
            {
                List<Point> moved = new List<Point>(moveOrigin.Points.Count);
                for (int i = 0; i < moveOrigin.Points.Count; i += 1)
                {
                    moved.Add(new Point(moveOrigin.Points[i].X + dx, moveOrigin.Points[i].Y + dy));
                }
                mark.Points = moved;
            }
            else
            {
                mark.Points = null;
            }
        }

        private void DrawSelectionOutline(Graphics g, Annotation mark)
        {
            Rectangle box = Rectangle.Inflate(MeasureAnnotation(mark), 3, 3);
            using (Pen halo = new Pen(Color.FromArgb(220, 255, 255, 255), 3f))
            {
                halo.LineJoin = System.Drawing.Drawing2D.LineJoin.Round;
                g.DrawRectangle(halo, box.X, box.Y, box.Width, box.Height);
            }
            using (Pen pen = new Pen(Color.FromArgb(240, Accent), 1.4f))
            {
                pen.DashStyle = System.Drawing.Drawing2D.DashStyle.Dash;
                g.DrawRectangle(pen, box.X, box.Y, box.Width, box.Height);
            }
        }

        // ---- inline text editing -------------------------------------------------

        private static bool IsLightInk(Color color)
        {
            double luminance = 0.299 * color.R + 0.587 * color.G + 0.114 * color.B;
            return luminance > 165.0;
        }

        private void BeginText(Point where)
        {
            if (activeText != null) CommitText();
            const int initialWidth = 160;
            int x = where.X;
            if (x < 4) x = 4;
            if (x + initialWidth > ClientSize.Width - 4) x = Math.Max(4, ClientSize.Width - 4 - initialWidth);
            int height = TextFont.Height + 10;
            int y = where.Y;
            if (y + height > ClientSize.Height - 4) y = Math.Max(4, ClientSize.Height - 4 - height);

            Color ink = Palette[colorIndex];
            TextBox box = new TextBox();
            box.Name = "text-input";
            box.Font = TextFont;
            box.ForeColor = ink;
            box.BackColor = IsLightInk(ink) ? Color.FromArgb(38, 38, 42) : Color.White;
            box.BorderStyle = BorderStyle.FixedSingle;
            box.Multiline = false;
            box.AutoSize = false;
            box.Size = new Size(initialWidth, height);
            box.Location = new Point(x, y);
            box.Leave += OnTextLeave;
            box.TextChanged += OnTextChanged;
            box.KeyDown += OnTextKeyDown;
            Controls.Add(box);
            box.BringToFront();
            activeText = box;
            box.Focus();
        }

        private void OnTextKeyDown(object sender, KeyEventArgs e)
        {
            if (sender != activeText) return;
            if (e.KeyCode == Keys.Escape)
            {
                e.Handled = true;
                e.SuppressKeyPress = true;
                CancelText();
            }
            else if (e.KeyCode == Keys.Enter)
            {
                e.Handled = true;
                e.SuppressKeyPress = true;
                CommitText();
            }
        }

        private void OnTextChanged(object sender, EventArgs e)
        {
            TextBox box = sender as TextBox;
            if (box == null || box != activeText) return;
            string sample = box.Text.Length == 0 ? " " : box.Text;
            int measured = TextRenderer.MeasureText(sample, TextFont).Width;
            int maxWidth = Math.Max(160, ClientSize.Width - box.Left - 8);
            int wanted = Math.Min(maxWidth, Math.Max(160, measured + 18));
            if (box.Width != wanted) box.Width = wanted;
        }

        private void OnTextLeave(object sender, EventArgs e)
        {
            if (sender == activeText) CommitText();
        }

        private void ReleaseText(TextBox box)
        {
            box.Leave -= OnTextLeave;
            box.TextChanged -= OnTextChanged;
            box.KeyDown -= OnTextKeyDown;
            Controls.Remove(box);
            box.Dispose();
        }

        private void CommitText()
        {
            TextBox box = activeText;
            if (box == null) return;
            activeText = null;
            string value = box.Text;
            Point origin = box.Location;
            Color ink = box.ForeColor;
            ReleaseText(box);
            if (value.Trim().Length > 0)
            {
                Annotation mark = new Annotation();
                mark.Kind = ToolText;
                mark.From = origin;
                mark.To = origin;
                mark.Color = ink;
                mark.Width = 1f;
                mark.Text = value;
                annotations.Add(mark);
            }
            if (!IsDisposed) Focus();
            Invalidate();
        }

        private void CancelText()
        {
            TextBox box = activeText;
            if (box == null) return;
            activeText = null;
            ReleaseText(box);
            if (!IsDisposed) Focus();
            Invalidate();
        }

        // ---- compositing ---------------------------------------------------------

        /// <summary>Composite the selection and its marks into the returned bitmap.</summary>
        private void Confirm()
        {
            if (activeText != null) CommitText();
            Rectangle safe = Rectangle.Intersect(Selection, new Rectangle(0, 0, frozen.Width, frozen.Height));
            if (safe.Width < 1 || safe.Height < 1)
            {
                Cancelled = true;
                Close();
                return;
            }

            Bitmap output = new Bitmap(safe.Width, safe.Height, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(output))
            {
                g.DrawImage(frozen, new Rectangle(0, 0, safe.Width, safe.Height), safe, GraphicsUnit.Pixel);
                if (annotations.Count > 0)
                {
                    g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                    g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                    g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
                    g.TranslateTransform(-safe.X, -safe.Y);
                    foreach (Annotation mark in annotations) DrawAnnotation(g, mark);
                }
            }

            Result = output;
            Selection = safe;
            Cancelled = false;
            Close();
        }

        private static void DrawAnnotation(Graphics g, Annotation mark)
        {
            if (mark.Kind == ToolText)
            {
                if (mark.Text == null || mark.Text.Length == 0) return;
                using (SolidBrush brush = new SolidBrush(mark.Color))
                {
                    g.DrawString(mark.Text, TextFont, brush, mark.From.X, mark.From.Y);
                }
                return;
            }

            if (mark.Kind == ToolPen)
            {
                if (mark.Points == null || mark.Points.Count < 2) return;
                using (Pen pen = new Pen(mark.Color, mark.Width))
                {
                    pen.StartCap = System.Drawing.Drawing2D.LineCap.Round;
                    pen.EndCap = System.Drawing.Drawing2D.LineCap.Round;
                    pen.LineJoin = System.Drawing.Drawing2D.LineJoin.Round;
                    g.DrawLines(pen, mark.Points.ToArray());
                }
                return;
            }

            using (Pen pen = new Pen(mark.Color, mark.Width))
            {
                pen.StartCap = System.Drawing.Drawing2D.LineCap.Round;
                pen.EndCap = System.Drawing.Drawing2D.LineCap.Round;
                pen.LineJoin = System.Drawing.Drawing2D.LineJoin.Round;

                if (mark.Kind == ToolRect)
                {
                    Rectangle box = Normalize(mark.From, mark.To);
                    if (box.Width < 1 || box.Height < 1) return;
                    g.DrawRectangle(pen, box.X, box.Y, box.Width, box.Height);
                    return;
                }

                if (mark.Kind == ToolEllipse)
                {
                    Rectangle box = Normalize(mark.From, mark.To);
                    if (box.Width < 1 || box.Height < 1) return;
                    g.DrawEllipse(pen, box.X, box.Y, box.Width, box.Height);
                    return;
                }

                g.DrawLine(pen, mark.From, mark.To);
                PointF left;
                PointF right;
                GetArrowHead(mark, out left, out right);
                g.DrawLine(pen, mark.To, left);
                g.DrawLine(pen, mark.To, right);
            }
        }

        private static Rectangle Normalize(Point from, Point to)
        {
            int x = Math.Min(from.X, to.X);
            int y = Math.Min(from.Y, to.Y);
            return new Rectangle(x, y, Math.Abs(to.X - from.X), Math.Abs(to.Y - from.Y));
        }

        private Point ClampToSelection(Point point)
        {
            int x = Math.Max(Selection.Left, Math.Min(Selection.Right - 1, point.X));
            int y = Math.Max(Selection.Top, Math.Min(Selection.Bottom - 1, point.Y));
            return new Point(x, y);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.DrawImageUnscaled(frozen, 0, 0);
            g.FillRectangle(Veil, new Rectangle(0, 0, ClientSize.Width, ClientSize.Height));

            if (Selection.Width <= 0 || Selection.Height <= 0)
            {
                DrawHint(g);
                return;
            }

            System.Drawing.Drawing2D.GraphicsState state = g.Save();
            g.SetClip(Selection);
            g.DrawImageUnscaled(frozen, 0, 0);
            g.Restore(state);

            if (annotations.Count > 0 || pending != null)
            {
                System.Drawing.Drawing2D.SmoothingMode oldSmoothing = g.SmoothingMode;
                System.Drawing.Text.TextRenderingHint oldHint = g.TextRenderingHint;
                System.Drawing.Drawing2D.GraphicsState clip = g.Save();
                g.SetClip(Selection);
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
                foreach (Annotation mark in annotations) DrawAnnotation(g, mark);
                if (pending != null) DrawAnnotation(g, pending);
                if (selectedIndex >= 0 && selectedIndex < annotations.Count)
                {
                    DrawSelectionOutline(g, annotations[selectedIndex]);
                }
                g.Restore(clip);
                g.SmoothingMode = oldSmoothing;
                g.TextRenderingHint = oldHint;
            }

            using (Pen border = new Pen(Color.FromArgb(255, 255, 255), 1f))
            {
                g.DrawRectangle(border, Selection.X, Selection.Y, Selection.Width - 1, Selection.Height - 1);
            }

            string badge = Selection.Width.ToString() + " \u00d7 " + Selection.Height.ToString();
            SizeF badgeSize = g.MeasureString(badge, LabelFont);
            float badgeX = Selection.X;
            float badgeY = Selection.Y > 30f ? Selection.Y - 28f : Selection.Bottom + 8f;
            using (SolidBrush back = new SolidBrush(Color.FromArgb(210, 0, 0, 0)))
            {
                g.FillRectangle(back, badgeX, badgeY, badgeSize.Width + 14f, badgeSize.Height + 6f);
            }
            g.DrawString(badge, LabelFont, Brushes.White, badgeX + 7f, badgeY + 3f);
        }

        private void DrawHint(Graphics g)
        {
            string hint = "拖动鼠标选择截图区域    \u00b7    Esc 取消    \u00b7    右键取消";
            SizeF size = g.MeasureString(hint, LabelFont);
            float x = (ClientSize.Width - size.Width) / 2f;
            float y = 56f;
            using (SolidBrush back = new SolidBrush(Color.FromArgb(190, 0, 0, 0)))
            {
                g.FillRectangle(back, x - 16f, y - 9f, size.Width + 32f, size.Height + 18f);
            }
            g.DrawString(hint, LabelFont, Brushes.White, x, y);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            started = DateTime.UtcNow;
            if (e.Button == MouseButtons.Right)
            {
                if (activeText != null)
                {
                    CancelText();
                    return;
                }
                Cancelled = true;
                Close();
                return;
            }
            if (e.Button != MouseButtons.Left) return;
            if (activeText != null)
            {
                // First click settles the text that is being typed.
                CommitText();
                return;
            }

            if (editing)
            {
                if (!Selection.Contains(e.Location)) return;
                if (tool == ToolMove)
                {
                    int hit = HitTestAnnotation(e.Location);
                    if (hit >= 0)
                    {
                        selectedIndex = hit;
                        movingAnnotation = true;
                        moveStart = e.Location;
                        moveOrigin = CloneAnnotation(annotations[hit]);
                        Cursor = Cursors.SizeAll;
                    }
                    else
                    {
                        selectedIndex = -1;
                        movingAnnotation = false;
                        moveOrigin = null;
                        Cursor = Cursors.Default;
                    }
                    Invalidate();
                    return;
                }
                if (tool == ToolText)
                {
                    BeginText(e.Location);
                    return;
                }
                annotating = true;
                pending = new Annotation();
                pending.Kind = tool;
                pending.From = e.Location;
                pending.To = e.Location;
                pending.Color = Palette[colorIndex];
                pending.Width = tool == ToolPen ? 3.2f : (tool == ToolArrow ? 3.0f : 2.8f);
                if (tool == ToolPen)
                {
                    pending.Points = new List<Point>();
                    pending.Points.Add(e.Location);
                }
                Invalidate();
                return;
            }

            press = e.Location;
            dragging = true;
            Selection = new Rectangle(e.Location, Size.Empty);
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (movingAnnotation && moveOrigin != null)
            {
                MoveSelectedAnnotation(e.Location);
                Invalidate();
                return;
            }
            if (annotating && pending != null)
            {
                Point point = ClampToSelection(e.Location);
                if (pending.Kind == ToolPen)
                {
                    Point last = pending.Points[pending.Points.Count - 1];
                    if (Math.Abs(point.X - last.X) + Math.Abs(point.Y - last.Y) < 2) return;
                    pending.Points.Add(point);
                }
                else
                {
                    pending.To = point;
                }
                Invalidate();
                return;
            }
            if (editing && tool == ToolMove && activeText == null)
            {
                Cursor = HitTestAnnotation(e.Location) >= 0 ? Cursors.SizeAll : Cursors.Default;
            }
            if (!dragging) return;
            int x1 = Math.Min(press.X, e.X);
            int y1 = Math.Min(press.Y, e.Y);
            int x2 = Math.Max(press.X, e.X);
            int y2 = Math.Max(press.Y, e.Y);
            Selection = new Rectangle(x1, y1, x2 - x1, y2 - y1);
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (movingAnnotation)
            {
                movingAnnotation = false;
                moveOrigin = null;
                if (!IsDisposed && activeText == null && tool == ToolMove)
                {
                    Cursor = HitTestAnnotation(e.Location) >= 0 ? Cursors.SizeAll : Cursors.Default;
                }
                Invalidate();
                return;
            }
            if (annotating)
            {
                annotating = false;
                if (pending != null)
                {
                    bool keep;
                    if (pending.Kind == ToolPen)
                    {
                        keep = pending.Points != null && pending.Points.Count >= 2;
                    }
                    else
                    {
                        int reach = Math.Abs(pending.To.X - pending.From.X) + Math.Abs(pending.To.Y - pending.From.Y);
                        keep = reach >= 4;
                    }
                    if (keep) annotations.Add(pending);
                    pending = null;
                }
                Invalidate();
                return;
            }

            if (!dragging) return;
            dragging = false;
            if (Selection.Width >= 5 && Selection.Height >= 5)
            {
                EnterEditing();
                return;
            }
            // A stray click keeps the mode open instead of cancelling it.
            Selection = Rectangle.Empty;
            Invalidate();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            clock.Stop();
            clock.Dispose();
            tooltips.Dispose();
            base.OnFormClosed(e);
        }
    }
}
