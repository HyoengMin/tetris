using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// ───────────── 게임 규칙 (화면과 무관) ─────────────
public class Game
{
    public const int W = 10, H = 24, Hidden = 4;   // 위 4줄은 보이지 않는 대기 공간
    public const double LockDelay = 0.5, ClearTime = 0.22;
    const int MaxLockResets = 15;

    // 조각 순서: I O T S Z J L
    static readonly string[] Shapes = {
        "....XXXX........", "XXXX", ".X.XXX...", ".XXXX....", "XX..XX...", "X..XXX...", "..XXXX..."
    };
    static readonly int[] Sizes = { 4, 2, 3, 3, 3, 3, 3 };

    // SRS 벽차기 (x, 위쪽이 +인 y)
    static readonly int[][] KickA = { P(0,0), P(-1,0), P(-1,1), P(0,-2), P(-1,-2) };
    static readonly int[][] KickB = { P(0,0), P(1,0), P(1,-1), P(0,2), P(1,2) };
    static readonly int[][] KickC = { P(0,0), P(1,0), P(1,1), P(0,-2), P(1,-2) };
    static readonly int[][] KickD = { P(0,0), P(-1,0), P(-1,-1), P(0,2), P(-1,2) };
    static readonly int[][] KickI1 = { P(0,0), P(-2,0), P(1,0), P(-2,-1), P(1,2) };
    static readonly int[][] KickI2 = { P(0,0), P(2,0), P(-1,0), P(2,1), P(-1,-2) };
    static readonly int[][] KickI3 = { P(0,0), P(-1,0), P(2,0), P(-1,2), P(2,-1) };
    static readonly int[][] KickI4 = { P(0,0), P(1,0), P(-2,0), P(1,-2), P(-2,1) };
    static int[] P(int x, int y) { return new int[] { x, y }; }

    public int[,] Board = new int[H, W];           // 0 = 빈칸, 1~7 = 조각 색
    public int Type, Rot, X, Y;
    public int Hold = -1;
    public bool HoldUsed, Over;
    public int Score, Lines, Level = 1, Combo = -1;
    public List<int> Next = new List<int>();
    public List<int> Clearing = new List<int>();   // 지워지는 중인 줄
    public double ClearLeft;
    public string Message = "";
    public double MessageLeft;

    public Action<Sfx> OnSound;                    // 소리를 낼 순간을 화면 쪽에 알림
    void Emit(Sfx s) { if (OnSound != null) OnSound(s); }

    readonly Random rng;
    double fall, lockTime;
    int lockResets, lowest;                        // lowest: 이 조각이 내려간 가장 낮은 위치
    int waitDx, waitRot; bool waitHold;            // 줄이 지워지는 동안 누른 키

    public Game() : this(new Random()) { }
    public Game(Random r) { rng = r; Spawn(TakeNext()); }

    public bool Active { get { return !Over && Clearing.Count == 0; } }

    int TakeNext()
    {
        while (Next.Count < 7)
        {
            int[] bag = { 0, 1, 2, 3, 4, 5, 6 };
            for (int i = 6; i > 0; i--)
            {
                int j = rng.Next(i + 1), t = bag[i];
                bag[i] = bag[j]; bag[j] = t;
            }
            Next.AddRange(bag);
        }
        int n = Next[0];
        Next.RemoveAt(0);
        return n;
    }

    public void Spawn(int type)
    {
        Type = type; Rot = 0;
        X = type == 1 ? 4 : 3;
        Y = type == 0 ? Hidden - 3 : Hidden - 2;
        fall = 0; lockTime = 0; lockResets = 0;
        if (!Fits(X, Y, Rot)) { Over = true; return; }
        if (Fits(X, Y + 1, Rot)) Y++;
        lowest = Y;
    }

    public static List<Point> Cells(int type, int rot)
    {
        int n = Sizes[type];
        List<Point> list = new List<Point>(4);
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
                if (Shapes[type][y * n + x] == 'X')
                {
                    int cx = x, cy = y;
                    for (int r = 0; r < rot; r++) { int t = cx; cx = n - 1 - cy; cy = t; }
                    list.Add(new Point(cx, cy));
                }
        return list;
    }

    public bool Fits(int px, int py, int rot)
    {
        foreach (Point c in Cells(Type, rot))
        {
            int x = px + c.X, y = py + c.Y;
            if (x < 0 || x >= W || y < 0 || y >= H || Board[y, x] != 0) return false;
        }
        return true;
    }

    public int GhostY()
    {
        int y = Y;
        while (Fits(X, y + 1, Rot)) y++;
        return y;
    }

    // 바닥에 닿은 상태에서 움직일 때만 굳는 시간을 늘려 준다 (횟수 제한)
    void Moved()
    {
        if (Y >= lowest && Fits(X, Y + 1, Rot)) return;
        if (lockResets < MaxLockResets) { lockTime = 0; lockResets++; }
    }

    // 더 낮은 줄로 내려갔을 때만 처음부터 다시 센다. 제자리 회전으로 무한정 버티지 못하게 한다
    void Descended()
    {
        if (Y <= lowest) return;
        lowest = Y; lockTime = 0; lockResets = 0;
    }

    public bool Move(int dx)
    {
        if (Clearing.Count > 0) waitDx = dx;
        if (!Active || !Fits(X + dx, Y, Rot)) return false;
        X += dx; Moved();
        Emit(Sfx.Move);
        return true;
    }

    public bool Rotate(int dir)
    {
        if (Clearing.Count > 0) waitRot = dir;
        if (!Active || Type == 1) return false;
        int to = (Rot + dir + 4) % 4;
        int[][] kicks;
        if (Type == 0)
        {
            if ((Rot == 0 && to == 1) || (Rot == 3 && to == 2)) kicks = KickI1;
            else if ((Rot == 1 && to == 0) || (Rot == 2 && to == 3)) kicks = KickI2;
            else if ((Rot == 1 && to == 2) || (Rot == 0 && to == 3)) kicks = KickI3;
            else kicks = KickI4;
        }
        else kicks = to == 1 ? KickA : Rot == 1 ? KickB : to == 3 ? KickC : KickD;

        foreach (int[] k in kicks)
            if (Fits(X + k[0], Y - k[1], to))
            {
                X += k[0]; Y -= k[1]; Rot = to; Moved();
                Emit(Sfx.Rotate);
                return true;
            }
        return false;
    }

    public bool SoftDrop()
    {
        if (!Active || !Fits(X, Y + 1, Rot)) return false;
        Y++; Score++; fall = 0;
        Descended();
        return true;
    }

    public void HardDrop()
    {
        if (!Active) return;
        int y = GhostY();
        Score += (y - Y) * 2;
        Y = y;
        Emit(Sfx.Drop);
        Lock();
    }

    public void HoldPiece()
    {
        if (Clearing.Count > 0) waitHold = true;
        if (!Active || HoldUsed) return;
        int old = Hold;
        Hold = Type;
        Spawn(old < 0 ? TakeNext() : old);
        HoldUsed = true;
        Emit(Sfx.Hold);
    }

    void Lock()
    {
        bool visible = false;
        foreach (Point c in Cells(Type, Rot))
        {
            Board[Y + c.Y, X + c.X] = Type + 1;
            if (Y + c.Y >= Hidden) visible = true;
        }
        if (!visible) { Over = true; return; }

        for (int y = 0; y < H; y++)
        {
            bool full = true;
            for (int x = 0; x < W; x++) if (Board[y, x] == 0) { full = false; break; }
            if (full) Clearing.Add(y);
        }
        HoldUsed = false;
        if (Clearing.Count == 0) { Combo = -1; Spawn(TakeNext()); return; }

        int n = Clearing.Count;
        int[] pts = { 0, 100, 300, 500, 800 };
        string[] names = { "", "싱글", "더블", "트리플", "테트리스!" };
        Combo++;
        Score += (pts[n] + 50 * Combo) * Level;
        Lines += n;
        Emit(n == 4 ? Sfx.Tetris : n == 3 ? Sfx.Clear3 : n == 2 ? Sfx.Clear2 : Sfx.Clear1);
        if (Lines / 10 + 1 > Level) Emit(Sfx.LevelUp);
        Level = Lines / 10 + 1;
        Message = names[n] + (Combo > 0 ? "  " + Combo + " 콤보" : "");
        MessageLeft = 1.4;
        ClearLeft = ClearTime;
    }

    void RemoveLines()
    {
        foreach (int row in Clearing)              // 위에서부터 지우므로 번호가 밀리지 않음
        {
            for (int y = row; y > 0; y--)
                for (int x = 0; x < W; x++) Board[y, x] = Board[y - 1, x];
            for (int x = 0; x < W; x++) Board[0, x] = 0;
        }
        Clearing.Clear();
        Spawn(TakeNext());

        int dx = waitDx, rot = waitRot; bool hold = waitHold;
        waitDx = waitRot = 0; waitHold = false;
        if (hold) HoldPiece();
        if (rot != 0) Rotate(rot);
        if (dx != 0) Move(dx);
    }

    public double FallInterval()
    {
        int l = Math.Min(Level, 20) - 1;
        return Math.Pow(0.8 - l * 0.007, l);
    }

    public void Update(double dt)
    {
        if (MessageLeft > 0) MessageLeft -= dt;
        if (Over) return;
        if (Clearing.Count > 0)
        {
            ClearLeft -= dt;
            if (ClearLeft <= 0) RemoveLines();
            return;
        }
        if (Fits(X, Y + 1, Rot))
        {
            fall += dt;
            double step = FallInterval();
            while (fall >= step && Fits(X, Y + 1, Rot)) { fall -= step; Y++; Descended(); }
        }
        else
        {
            fall = 0;
            lockTime += dt;
            if (lockTime >= LockDelay) { Emit(Sfx.Land); Lock(); }
        }
    }
}

// ───────────── 창, 입력, 그리기 ─────────────
public class TetrisForm : Form
{
    public enum Screen_ { Title, Playing, Paused, Over }

    const int VW = 640, VH = 704, Cell = 32, BX = 160, BY = 32;   // 가상 화면 크기
    const double Das = 0.16, Arr = 0.04, SoftRate = 0.04;

    static readonly Color[] Colors = {
        Color.FromArgb(64, 201, 224),  Color.FromArgb(247, 201, 72), Color.FromArgb(178, 102, 222),
        Color.FromArgb(104, 200, 92),  Color.FromArgb(235, 80, 84),  Color.FromArgb(74, 120, 232),
        Color.FromArgb(244, 144, 56)
    };
    static readonly Color Bg = Color.FromArgb(38, 30, 48), Well = Color.FromArgb(20, 15, 27),
        Panel_ = Color.FromArgb(52, 42, 65), Ink = Color.FromArgb(246, 240, 250), Dim = Color.FromArgb(178, 165, 192);

    public Game G = new Game();
    public readonly SoundBank Sound = new SoundBank();
    public Screen_ State = Screen_.Title;
    public int Best;
    readonly string bestFile = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "tetris-best.txt");
    readonly string bestFallback = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Tetris", "tetris-best.txt");

    readonly Timer timer = new Timer();
    readonly Stopwatch clock = Stopwatch.StartNew();
    double last;
    readonly HashSet<Keys> held = new HashSet<Keys>();
    int dir; double dirTime, softTime;

    readonly Font fBig = F(34, true), fMid = F(20, true), fText = F(14, false), fLabel = F(14, true), fNum = F(22, true);
    static Font F(float px, bool bold)
    {
        return new Font("Malgun Gothic", px, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
    }

    public TetrisForm()
    {
        Text = "테트리스";
        DoubleBuffered = true;
        ResizeRedraw = true;
        KeyPreview = true;
        ImeMode = ImeMode.Disable;                 // 한글 입력 상태에서도 글자 키가 동작하도록
        AutoScaleMode = AutoScaleMode.None;
        BackColor = Bg;
        StartPosition = FormStartPosition.CenterScreen;
        Rectangle area = Screen.PrimaryScreen.WorkingArea;
        double dpi;
        using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) dpi = g.DpiX / 96.0;
        double s = Math.Min(dpi * 1.1, Math.Min(area.Height * 0.88 / VH, area.Width * 0.9 / VW));
        ClientSize = new Size((int)(VW * s), (int)(VH * s));
        MinimumSize = new Size(400, 460);
        Best = LoadBest();

        timer.Interval = 15;
        timer.Tick += delegate { Tick(); };
        timer.Start();
    }

    void Tick()
    {
        double now = clock.Elapsed.TotalSeconds, dt = Math.Min(now - last, 0.1);
        last = now;
        if (State != Screen_.Playing) return;

        if (dir != 0)
        {
            dirTime += dt;
            while (dirTime >= Das + Arr) { dirTime -= Arr; if (!G.Move(dir)) { dirTime = Das; break; } }
        }
        if (held.Contains(Keys.Down))
        {
            softTime += dt;
            while (softTime >= SoftRate) { softTime -= SoftRate; G.SoftDrop(); }
        }
        G.Update(dt);
        CheckOver();
        Invalidate();
    }

    void CheckOver()
    {
        if (!G.Over || State != Screen_.Playing) return;
        State = Screen_.Over;
        Sound.Play(Sfx.Over);
        SaveBest();
    }

    void SaveBest()
    {
        if (G.Score <= Best) return;
        int saved = LoadBest();                    // 다른 창에서 더 높은 점수를 저장했을 수 있음
        Best = Math.Max(G.Score, saved);
        if (saved >= G.Score) return;
        if (WriteBest(bestFile)) return;
        try { Directory.CreateDirectory(Path.GetDirectoryName(bestFallback)); } catch (Exception) { }
        WriteBest(bestFallback);                   // 실행 폴더에 쓸 수 없을 때
    }

    bool WriteBest(string path)
    {
        try { File.WriteAllText(path, Best.ToString()); return true; } catch (Exception) { return false; }
    }

    int LoadBest() { return Math.Max(ReadBest(bestFile), ReadBest(bestFallback)); }

    static int ReadBest(string path)
    {
        int v = 0;
        try { if (File.Exists(path)) int.TryParse(File.ReadAllText(path), out v); } catch (Exception) { }
        return Math.Max(0, v);
    }

    void NewGame() { SaveBest(); G = new Game(); G.OnSound = delegate(Sfx s) { Sound.Play(s); }; Resume(); }

    // held는 실제로 눌린 키이므로 여기서 비우지 않는다. 비우면 길게 누른 키가 다시 눌린 것으로 처리된다
    void Resume() { dir = HeldDir(); dirTime = softTime = 0; State = Screen_.Playing; }

    void Pause() { State = Screen_.Paused; Invalidate(); }

    int HeldDir() { return held.Contains(Keys.Left) ? -1 : held.Contains(Keys.Right) ? 1 : 0; }

    [DllImport("imm32.dll")] static extern int ImmGetVirtualKey(IntPtr hwnd);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Alt) { base.OnKeyDown(e); return; }  // Alt+F4 등은 그대로
        e.Handled = e.SuppressKeyPress = true;
        Keys k = e.KeyCode;
        if (k == Keys.ProcessKey) k = (Keys)ImmGetVirtualKey(Handle);   // 한글 입력기가 가로챈 키
        if (!held.Add(k)) return;                  // 윈도우의 키 반복은 무시하고 직접 처리

        if (k == Keys.M)
        {
            Sound.Muted = !Sound.Muted;
            if (Sound.Muted) Sound.Stop();
            Invalidate();
            return;
        }
        if (State != Screen_.Playing)
        {
            if (State == Screen_.Paused && (k == Keys.P || k == Keys.Escape || k == Keys.Enter)) Resume();
            else if (State == Screen_.Paused && k == Keys.R) NewGame();
            else if (State != Screen_.Paused && (k == Keys.Enter || k == Keys.R)) NewGame();
            Invalidate();
            return;
        }
        switch (k)
        {
            case Keys.Left: dir = -1; dirTime = 0; G.Move(-1); break;
            case Keys.Right: dir = 1; dirTime = 0; G.Move(1); break;
            case Keys.Down: softTime = 0; G.SoftDrop(); break;
            case Keys.Up: case Keys.X: G.Rotate(1); break;
            case Keys.Z: case Keys.ControlKey: G.Rotate(-1); break;
            case Keys.Space: G.HardDrop(); break;
            case Keys.C: case Keys.ShiftKey: G.HoldPiece(); break;
            case Keys.P: case Keys.Escape: Pause(); break;
            case Keys.R: NewGame(); break;
        }
        CheckOver();
        Invalidate();
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        held.Remove(e.KeyCode);
        if (e.KeyCode == Keys.Left || e.KeyCode == Keys.Right)
        {
            int d = HeldDir();
            if (d != dir) { dir = d; dirTime = 0; }
        }
        base.OnKeyUp(e);
    }

    protected override void OnDeactivate(EventArgs e)
    {
        held.Clear(); dir = 0;
        if (State == Screen_.Playing) Pause();     // 다른 창으로 가면 자동 일시정지
        base.OnDeactivate(e);
    }

    protected override void OnFormClosing(FormClosingEventArgs e) { SaveBest(); base.OnFormClosing(e); }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { timer.Dispose(); Sound.Dispose(); ClearSprites(); }
        base.Dispose(disposing);
    }

    protected override void OnPaint(PaintEventArgs e) { Render(e.Graphics, ClientSize); }

    public void Render(Graphics g, Size size)
    {
        g.Clear(Bg);
        float s = Math.Min(size.Width / (float)VW, size.Height / (float)VH);
        if (s <= 0) return;
        int px = (int)(Cell * s);                  // 칸을 정수 픽셀로 맞춰 선명하고 빠르게 그림
        if (px < 1) return;
        s = px / (float)Cell;
        offX = (int)((size.Width - VW * s) / 2); offY = (int)((size.Height - VH * s) / 2);
        if (px != cellPx) { ClearSprites(); cellPx = px; }
        g.TranslateTransform(offX, offY);
        g.ScaleTransform(s, s);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;

        DrawBoard(g);
        DrawSides(g);
        if (State == Screen_.Title) Overlay(g, "테트리스", "Enter 키로 시작");
        else if (State == Screen_.Paused) Overlay(g, "일시정지", "P 계속하기   R 새 게임");
        else if (State == Screen_.Over) Overlay(g, "게임 오버", G.Score.ToString("N0") + "점   Enter 다시 하기");
    }

    // 큰 블록은 색마다 한 번만 그려 두고 복사한다
    readonly Bitmap[] sprites = new Bitmap[7];
    int cellPx, offX, offY;

    void ClearSprites()
    {
        for (int i = 0; i < sprites.Length; i++)
            if (sprites[i] != null) { sprites[i].Dispose(); sprites[i] = null; }
    }

    void BoardBlock(Graphics g, int type, int col, int row)
    {
        if (sprites[type] == null)
        {
            Bitmap b = new Bitmap(cellPx, cellPx, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            using (Graphics bg = Graphics.FromImage(b))
            {
                bg.SmoothingMode = SmoothingMode.AntiAlias;
                Block(bg, type, 0, 0, cellPx, 255);
            }
            sprites[type] = b;
        }
        GraphicsState st = g.Save();
        g.ResetTransform();
        g.DrawImage(sprites[type], new Rectangle(offX + (BX / Cell + col) * cellPx, offY + (BY / Cell + row) * cellPx, cellPx, cellPx));
        g.Restore(st);
    }

    void DrawBoard(Graphics g)
    {
        int bw = Game.W * Cell, bh = (Game.H - Game.Hidden) * Cell;
        Box(g, Panel_, BX - 8, BY - 8, bw + 16, bh + 16, 10);
        using (Brush b = new SolidBrush(Well)) g.FillRectangle(b, BX, BY, bw, bh);
        using (Pen p = new Pen(Color.FromArgb(16, 255, 255, 255)))
        {
            for (int x = 1; x < Game.W; x++) g.DrawLine(p, BX + x * Cell, BY, BX + x * Cell, BY + bh);
            for (int y = 1; y < Game.H - Game.Hidden; y++) g.DrawLine(p, BX, BY + y * Cell, BX + bw, BY + y * Cell);
        }
        for (int y = Game.Hidden; y < Game.H; y++)
            for (int x = 0; x < Game.W; x++)
                if (G.Board[y, x] != 0) BoardBlock(g, G.Board[y, x] - 1, x, y - Game.Hidden);

        if (G.Clearing.Count > 0)
        {
            double t = Math.Max(0, Math.Min(1, G.ClearLeft / Game.ClearTime));
            using (Brush b = new SolidBrush(Color.FromArgb((int)(255 - 120 * t), 255, 255, 255)))
                foreach (int row in G.Clearing)
                    if (row >= Game.Hidden) g.FillRectangle(b, BX, BY + (row - Game.Hidden) * Cell, bw, Cell);
        }
        else if (State != Screen_.Title && !G.Over)
        {
            int ghost = G.GhostY();
            foreach (Point c in Game.Cells(G.Type, G.Rot))
            {
                int gy = ghost + c.Y - Game.Hidden, px = BX + (G.X + c.X) * Cell;
                if (gy >= 0)
                    using (Pen p = new Pen(Color.FromArgb(170, Colors[G.Type]), 2))
                    using (GraphicsPath r = Round(px + 3, BY + gy * Cell + 3, Cell - 6, Cell - 6, 5)) g.DrawPath(p, r);
            }
            foreach (Point c in Game.Cells(G.Type, G.Rot))
            {
                int py = G.Y + c.Y - Game.Hidden;
                if (py >= 0) BoardBlock(g, G.Type, G.X + c.X, py);
            }
        }
        if (G.MessageLeft > 0 && State == Screen_.Playing)
        {
            int a = (int)(255 * Math.Min(1, G.MessageLeft / 0.4));
            Center(g, G.Message, fMid, Color.FromArgb(a, Ink), BX, BY + 90, bw);
        }
    }

    void DrawSides(Graphics g)
    {
        const int L = 16, R = 504, PW = 120;
        Box(g, Panel_, L, 24, PW, 116, 10);
        Say(g, "보관", fLabel, Dim, L + 12, 32);
        if (G.Hold >= 0) Mini(g, G.Hold, L + PW / 2, 96, 22, G.HoldUsed ? 90 : 255);

        Stat(g, "점수", G.Score, L, 164);
        Stat(g, "최고 점수", Math.Max(Best, G.Score), L, 228);
        Stat(g, "레벨", G.Level, L, 292);
        Stat(g, "지운 줄", G.Lines, L, 356);

        Box(g, Panel_, R, 24, PW, 356, 10);
        Say(g, "다음", fLabel, Dim, R + 12, 32);
        if (State != Screen_.Title)
            for (int i = 0; i < 5 && i < G.Next.Count; i++) Mini(g, G.Next[i], R + PW / 2, 90 + i * 62, 20, 255);

        string[,] help = { { "← →", "이동" }, { "↓", "내리기" }, { "↑ X", "회전" }, { "Z", "반대 회전" },
                           { "Space", "바로 놓기" }, { "C", "보관" }, { "P", "일시정지" }, { "R", "새 게임" },
                           { "M", Sound.Muted ? "소리 켜기" : "소리 끄기" } };
        for (int i = 0; i < help.GetLength(0); i++)
        {
            Say(g, help[i, 0], fLabel, Ink, R, 404 + i * 32);
            Say(g, help[i, 1], fText, Dim, R + 52, 404 + i * 32);
        }
    }

    void Stat(Graphics g, string label, int value, int x, int y)
    {
        Say(g, label, fLabel, Dim, x, y);
        string t = value.ToString("N0");
        float w = g.MeasureString(t, fNum, 1000, StringFormat.GenericTypographic).Width;
        if (w <= 120) Say(g, t, fNum, Ink, x, y + 19);
        else using (Font f = F(fNum.Size * 120 / w, true)) Say(g, t, f, Ink, x, y + 21);   // 큰 점수가 게임판을 침범하지 않게
    }

    void Mini(Graphics g, int type, int cx, int cy, int cell, int alpha)
    {
        int x0 = 9, y0 = 9, x1 = 0, y1 = 0;
        List<Point> cells = Game.Cells(type, 0);
        foreach (Point c in cells)
        {
            x0 = Math.Min(x0, c.X); y0 = Math.Min(y0, c.Y); x1 = Math.Max(x1, c.X + 1); y1 = Math.Max(y1, c.Y + 1);
        }
        foreach (Point c in cells)
            Block(g, type, cx + (c.X - (x0 + x1) / 2f) * cell, cy + (c.Y - (y0 + y1) / 2f) * cell, cell, alpha);
    }

    static void Block(Graphics g, int type, float x, float y, float c, int alpha)
    {
        Color k = Color.FromArgb(alpha, Colors[type]);
        float u = c / 32f;
        using (GraphicsPath p = Round(x + u, y + u, c - 2 * u, c - 2 * u, 5 * u))
        using (Brush b = new SolidBrush(Mix(k, Color.Black, 0.34f))) g.FillPath(b, p);
        using (GraphicsPath p = Round(x + u, y + u, c - 2 * u, c - 6 * u, 5 * u))
        using (Brush b = new SolidBrush(Mix(k, Color.White, 0.38f))) g.FillPath(b, p);
        using (GraphicsPath p = Round(x + u, y + 4 * u, c - 2 * u, c - 9 * u, 5 * u))
        using (Brush b = new SolidBrush(k)) g.FillPath(b, p);
    }

    static Color Mix(Color a, Color b, float t)
    {
        return Color.FromArgb(a.A, (int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
    }

    void Overlay(Graphics g, string title, string sub)
    {
        int bw = Game.W * Cell, bh = (Game.H - Game.Hidden) * Cell;
        using (Brush b = new SolidBrush(Color.FromArgb(205, Well))) g.FillRectangle(b, BX, BY, bw, bh);
        if (State == Screen_.Title)
            for (int i = 0; i < 7; i++) Mini(g, i, BX + (i < 4 ? 46 + i * 76 : 84 + (i - 4) * 76), i < 4 ? 220 : 270, 17, 255);
        Center(g, title, fBig, Ink, BX, BY + 270, bw);
        Center(g, sub, fText, Ink, BX, BY + 326, bw);
    }

    static void Say(Graphics g, string t, Font f, Color c, float x, float y)
    {
        using (Brush b = new SolidBrush(c)) g.DrawString(t, f, b, x, y, StringFormat.GenericTypographic);
    }

    static void Center(Graphics g, string t, Font f, Color c, float x, float y, float w)
    {
        using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Center })
        using (Brush b = new SolidBrush(c)) g.DrawString(t, f, b, new RectangleF(x, y, w, 60), sf);
    }

    static void Box(Graphics g, Color c, float x, float y, float w, float h, float r)
    {
        using (GraphicsPath p = Round(x, y, w, h, r))
        using (Brush b = new SolidBrush(c)) g.FillPath(b, p);
    }

    static GraphicsPath Round(float x, float y, float w, float h, float r)
    {
        GraphicsPath p = new GraphicsPath();
        float d = r * 2;
        p.AddArc(x, y, d, d, 180, 90);
        p.AddArc(x + w - d, y, d, d, 270, 90);
        p.AddArc(x + w - d, y + h - d, d, d, 0, 90);
        p.AddArc(x, y + h - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }
}

public static class Program
{
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

    [STAThread]
    public static void Main()
    {
        SetProcessDPIAware();
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new TetrisForm());
    }
}
