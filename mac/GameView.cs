using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Cell_ = System.Drawing.Point;

namespace TetrisMac
{
    // 입력과 그리기. Windows 버전의 TetrisForm과 같은 동작과 배치를 따른다.
    public class GameView : Control
    {
        public enum Screen_ { Title, Playing, Paused, Over }

        public const int VW = 640, VH = 704;           // 가상 화면 크기
        const int Cell = 32, BX = 160, BY = 32;
        const double Das = 0.16, Arr = 0.04, SoftRate = 0.04;

        static readonly Color[] Colors = {
            Color.FromRgb(64, 201, 224),  Color.FromRgb(247, 201, 72), Color.FromRgb(178, 102, 222),
            Color.FromRgb(104, 200, 92),  Color.FromRgb(235, 80, 84),  Color.FromRgb(74, 120, 232),
            Color.FromRgb(244, 144, 56)
        };
        public static readonly Color Bg = Color.FromRgb(38, 30, 48);
        static readonly Color Well = Color.FromRgb(20, 15, 27), Panel_ = Color.FromRgb(52, 42, 65),
            Ink = Color.FromRgb(246, 240, 250), Dim = Color.FromRgb(178, 165, 192);

        // 앱 안에는 쓸 수 없을 수 있으므로 사용자 폴더에 저장한다 (맥: ~/Library/Application Support/Tetris)
        public static readonly string DefaultBestFile = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Tetris", "tetris-best.txt");

        public Game G = new Game();
        public readonly GameSound Sound;
        public Screen_ State = Screen_.Title;
        public int Best;
        readonly string bestFile;

        readonly DispatcherTimer timer;
        readonly Stopwatch clock = Stopwatch.StartNew();
        double last;
        readonly HashSet<Key> held = new HashSet<Key>();
        int dir; double dirTime, softTime;
        public int Direction { get { return dir; } }

        public GameView(string bestFile, GameSound sound)
        {
            this.bestFile = bestFile; Sound = sound;
            Focusable = true;
            FocusAdorner = null;
            Best = LoadBest();
            timer = new DispatcherTimer(TimeSpan.FromMilliseconds(15), DispatcherPriority.Render, delegate { Tick(); });
            timer.Start();
        }

        // 테스트에서 실제 시계 대신 Advance로 시간을 직접 넘길 때 쓴다
        public void StopClock() { timer.Stop(); }

        public void Shutdown() { timer.Stop(); SaveBest(); Sound.Dispose(); }

        void Tick()
        {
            double now = clock.Elapsed.TotalSeconds, dt = Math.Min(now - last, 0.1);
            last = now;
            Advance(dt);
        }

        public void Advance(double dt)
        {
            if (State != Screen_.Playing) return;
            if (dir != 0)
            {
                dirTime += dt;
                while (dirTime >= Das + Arr) { dirTime -= Arr; if (!G.Move(dir)) { dirTime = Das; break; } }
            }
            if (held.Contains(Key.Down))
            {
                softTime += dt;
                while (softTime >= SoftRate) { softTime -= SoftRate; G.SoftDrop(); }
            }
            G.Update(dt);
            CheckOver();
            InvalidateVisual();
        }

        void CheckOver()
        {
            if (!G.Over || State != Screen_.Playing) return;
            State = Screen_.Over;
            Sound.Play(Sfx.Over);
            SaveBest();
        }

        // ── 최고 점수 ──
        public void SaveBest()
        {
            if (G.Score <= Best) return;
            int saved = LoadBest();                    // 다른 창에서 더 높은 점수를 저장했을 수 있음
            Best = Math.Max(G.Score, saved);
            if (saved >= G.Score) return;
            try { Directory.CreateDirectory(Path.GetDirectoryName(bestFile)); File.WriteAllText(bestFile, Best.ToString()); }
            catch (Exception) { }
        }

        int LoadBest()
        {
            int v = 0;
            try { if (File.Exists(bestFile)) int.TryParse(File.ReadAllText(bestFile), out v); } catch (Exception) { }
            return Math.Max(0, v);
        }

        // ── 상태 ──
        void NewGame() { SaveBest(); G = new Game(); G.OnSound = Sound.Play; Resume(); }

        // held는 실제로 눌린 키이므로 여기서 비우지 않는다. 비우면 길게 누른 키가 다시 눌린 것으로 처리된다
        void Resume() { dir = HeldDir(); dirTime = softTime = 0; State = Screen_.Playing; }

        int HeldDir() { return held.Contains(Key.Left) ? -1 : held.Contains(Key.Right) ? 1 : 0; }

        void ReleaseAll() { held.Clear(); dir = 0; }

        // 다른 창으로 가면 자동 일시정지
        public void LoseFocus()
        {
            ReleaseAll();
            if (State == Screen_.Playing) State = Screen_.Paused;
            InvalidateVisual();
        }

        // ── 키 입력 ──
        // 한글 자판에서는 글자 키가 다르게 올 수 있어, 알파벳이 아니면 자판에서의 위치로 판단한다
        static Key KeyOf(KeyEventArgs e)
        {
            bool letter = e.Key >= Key.A && e.Key <= Key.Z;
            if (letter || e.PhysicalKey == PhysicalKey.None) return e.Key;
            Key k = e.PhysicalKey.ToQwertyKey();
            return k == Key.None ? e.Key : k;
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            // Cmd+Q 등은 그대로 둔다. 맥은 Cmd를 누르는 동안 다른 키를 뗀 것을 알려 주지 않으므로 눌림 기록도 비운다
            if ((e.KeyModifiers & (KeyModifiers.Meta | KeyModifiers.Alt)) != 0 || e.Key == Key.LWin || e.Key == Key.RWin)
            {
                ReleaseAll(); base.OnKeyDown(e); return;
            }
            e.Handled = true;
            Key k = KeyOf(e);
            if (!held.Add(k)) return;                  // 키 반복은 무시하고 직접 처리

            if (k == Key.M)
            {
                Sound.Muted = !Sound.Muted;
                if (Sound.Muted) Sound.Stop();
                InvalidateVisual();
                return;
            }
            bool enter = k == Key.Enter;               // Key.Return과 같은 값
            if (State != Screen_.Playing)
            {
                if (State == Screen_.Paused && (k == Key.P || k == Key.Escape || enter)) Resume();
                else if (State == Screen_.Paused && k == Key.R) NewGame();
                else if (State != Screen_.Paused && (enter || k == Key.R)) NewGame();
                InvalidateVisual();
                return;
            }
            switch (k)
            {
                case Key.Left: dir = -1; dirTime = 0; G.Move(-1); break;
                case Key.Right: dir = 1; dirTime = 0; G.Move(1); break;
                case Key.Down: softTime = 0; G.SoftDrop(); break;
                case Key.Up: case Key.X: G.Rotate(1); break;
                case Key.Z: case Key.LeftCtrl: case Key.RightCtrl: G.Rotate(-1); break;
                case Key.Space: G.HardDrop(); break;
                case Key.C: case Key.LeftShift: case Key.RightShift: G.HoldPiece(); break;
                case Key.P: case Key.Escape: State = Screen_.Paused; break;
                case Key.R: NewGame(); break;
            }
            CheckOver();
            InvalidateVisual();
        }

        protected override void OnKeyUp(KeyEventArgs e)
        {
            held.Remove(KeyOf(e)); held.Remove(e.Key);
            int d = HeldDir();
            if (d != dir) { dir = d; dirTime = 0; }
            base.OnKeyUp(e);
        }

        // ── 그리기 ──
        public override void Render(DrawingContext g)
        {
            g.FillRectangle(new SolidColorBrush(Bg), new Rect(Bounds.Size));
            TopLevel top = TopLevel.GetTopLevel(this);
            double dpi = top == null ? 1 : top.RenderScaling;
            double w = Bounds.Width * dpi, h = Bounds.Height * dpi;
            int px = (int)(Cell * Math.Min(w / VW, h / VH));   // 칸을 정수 픽셀로 맞춰 선명하게 그림
            if (px < 1) return;
            double s = px / (double)Cell;
            double ox = Math.Floor((w - VW * s) / 2), oy = Math.Floor((h - VH * s) / 2);
            using (g.PushTransform(Matrix.CreateScale(s / dpi, s / dpi) * Matrix.CreateTranslation(ox / dpi, oy / dpi)))
            {
                DrawBoard(g);
                DrawSides(g);
                if (State == Screen_.Title) Overlay(g, "테트리스", "Enter 키로 시작");
                else if (State == Screen_.Paused) Overlay(g, "일시정지", "P 계속하기   R 새 게임");
                else if (State == Screen_.Over) Overlay(g, "게임 오버", G.Score.ToString("N0") + "점   Enter 다시 하기");
            }
        }

        void DrawBoard(DrawingContext g)
        {
            int bw = Game.W * Cell, rows = Game.H - Game.Hidden, bh = rows * Cell;
            Box(g, Panel_, BX - 8, BY - 8, bw + 16, bh + 16, 10);
            Box(g, Well, BX, BY, bw, bh, 0);
            Pen grid = new Pen(new SolidColorBrush(Color.FromArgb(16, 255, 255, 255)), 1);
            for (int x = 1; x < Game.W; x++) g.DrawLine(grid, new Point(BX + x * Cell, BY), new Point(BX + x * Cell, BY + bh));
            for (int y = 1; y < rows; y++) g.DrawLine(grid, new Point(BX, BY + y * Cell), new Point(BX + bw, BY + y * Cell));

            for (int y = Game.Hidden; y < Game.H; y++)
                for (int x = 0; x < Game.W; x++)
                    if (G.Board[y, x] != 0) Block(g, G.Board[y, x] - 1, BX + x * Cell, BY + (y - Game.Hidden) * Cell, Cell, 255);

            if (G.Clearing.Count > 0)
            {
                double t = Math.Max(0, Math.Min(1, G.ClearLeft / Game.ClearTime));
                foreach (int row in G.Clearing)
                    if (row >= Game.Hidden)
                        Box(g, Color.FromArgb((byte)(255 - 120 * t), 255, 255, 255), BX, BY + (row - Game.Hidden) * Cell, bw, Cell, 0);
            }
            else if (State != Screen_.Title && !G.Over)
            {
                int ghost = G.GhostY();
                Pen outline = new Pen(new SolidColorBrush(Alpha(Colors[G.Type], 170)), 2);
                List<Cell_> cells = Game.Cells(G.Type, G.Rot);
                foreach (Cell_ c in cells)
                {
                    int gy = ghost + c.Y - Game.Hidden;
                    if (gy >= 0)
                        g.DrawRectangle(null, outline, new Rect(BX + (G.X + c.X) * Cell + 3, BY + gy * Cell + 3, Cell - 6, Cell - 6), 5, 5);
                }
                foreach (Cell_ c in cells)
                {
                    int py = G.Y + c.Y - Game.Hidden;
                    if (py >= 0) Block(g, G.Type, BX + (G.X + c.X) * Cell, BY + py * Cell, Cell, 255);
                }
            }
            if (G.MessageLeft > 0 && State == Screen_.Playing)
                Center(g, G.Message, 20, true, Alpha(Ink, (byte)(255 * Math.Min(1, G.MessageLeft / 0.4))), BX, BY + 90, bw);
        }

        void DrawSides(DrawingContext g)
        {
            const int L = 16, R = 504, PW = 120;
            Box(g, Panel_, L, 24, PW, 116, 10);
            Say(g, "보관", 14, true, Dim, L + 12, 32);
            if (G.Hold >= 0) Mini(g, G.Hold, L + PW / 2, 96, 22, G.HoldUsed ? (byte)90 : (byte)255);

            Stat(g, "점수", G.Score, L, 164);
            Stat(g, "최고 점수", Math.Max(Best, G.Score), L, 228);
            Stat(g, "레벨", G.Level, L, 292);
            Stat(g, "지운 줄", G.Lines, L, 356);

            Box(g, Panel_, R, 24, PW, 356, 10);
            Say(g, "다음", 14, true, Dim, R + 12, 32);
            if (State != Screen_.Title)
                for (int i = 0; i < 5 && i < G.Next.Count; i++) Mini(g, G.Next[i], R + PW / 2, 90 + i * 62, 20, 255);

            string[,] help = { { "← →", "이동" }, { "↓", "내리기" }, { "↑ X", "회전" }, { "Z", "반대 회전" },
                               { "Space", "바로 놓기" }, { "C", "보관" }, { "P", "일시정지" }, { "R", "새 게임" },
                               { "M", Sound.Muted ? "소리 켜기" : "소리 끄기" } };
            for (int i = 0; i < help.GetLength(0); i++)
            {
                Say(g, help[i, 0], 14, true, Ink, R, 404 + i * 32);
                Say(g, help[i, 1], 14, false, Dim, R + 52, 404 + i * 32);
            }
        }

        static void Stat(DrawingContext g, string label, int value, int x, int y)
        {
            Say(g, label, 14, true, Dim, x, y);
            string t = value.ToString("N0");
            double w = Text(t, 22, true, Ink).Width;
            Say(g, t, w <= 120 ? 22 : 22 * 120 / w, true, Ink, x, y + (w <= 120 ? 19 : 21));   // 큰 점수가 게임판을 침범하지 않게
        }

        static void Mini(DrawingContext g, int type, double cx, double cy, int cell, byte alpha)
        {
            int x0 = 9, y0 = 9, x1 = 0, y1 = 0;
            List<Cell_> cells = Game.Cells(type, 0);
            foreach (Cell_ c in cells)
            {
                x0 = Math.Min(x0, c.X); y0 = Math.Min(y0, c.Y); x1 = Math.Max(x1, c.X + 1); y1 = Math.Max(y1, c.Y + 1);
            }
            foreach (Cell_ c in cells)
                Block(g, type, cx + (c.X - (x0 + x1) / 2.0) * cell, cy + (c.Y - (y0 + y1) / 2.0) * cell, cell, alpha);
        }

        static void Block(DrawingContext g, int type, double x, double y, double c, byte alpha)
        {
            Color k = Alpha(Colors[type], alpha);
            double u = c / 32;
            Box(g, Mix(k, Avalonia.Media.Colors.Black, 0.34), x + u, y + u, c - 2 * u, c - 2 * u, 5 * u);
            Box(g, Mix(k, Avalonia.Media.Colors.White, 0.38), x + u, y + u, c - 2 * u, c - 6 * u, 5 * u);
            Box(g, k, x + u, y + 4 * u, c - 2 * u, c - 9 * u, 5 * u);
        }

        void Overlay(DrawingContext g, string title, string sub)
        {
            int bw = Game.W * Cell, bh = (Game.H - Game.Hidden) * Cell;
            Box(g, Alpha(Well, 205), BX, BY, bw, bh, 0);
            if (State == Screen_.Title)
                for (int i = 0; i < 7; i++) Mini(g, i, BX + (i < 4 ? 46 + i * 76 : 84 + (i - 4) * 76), i < 4 ? 220 : 270, 17, 255);
            Center(g, title, 34, true, Ink, BX, BY + 270, bw);
            Center(g, sub, 14, false, Ink, BX, BY + 326, bw);
        }

        // ── 그리기 도우미 ──
        static readonly FontFamily Family = new FontFamily("Apple SD Gothic Neo, Malgun Gothic");
        static readonly Typeface Regular = new Typeface(Family), Bold = new Typeface(Family, FontStyle.Normal, FontWeight.Bold);

        static Color Alpha(Color c, byte a) { return Color.FromArgb(a, c.R, c.G, c.B); }

        static Color Mix(Color a, Color b, double t)
        {
            return Color.FromArgb(a.A, (byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));
        }

        static FormattedText Text(string t, double size, bool bold, Color c)
        {
            return new FormattedText(t, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, bold ? Bold : Regular, size, new SolidColorBrush(c));
        }

        static void Say(DrawingContext g, string t, double size, bool bold, Color c, double x, double y)
        {
            g.DrawText(Text(t, size, bold, c), new Point(x, y));
        }

        static void Center(DrawingContext g, string t, double size, bool bold, Color c, double x, double y, double w)
        {
            FormattedText f = Text(t, size, bold, c);
            g.DrawText(f, new Point(x + (w - f.Width) / 2, y));
        }

        static void Box(DrawingContext g, Color c, double x, double y, double w, double h, double r)
        {
            g.DrawRectangle(new SolidColorBrush(c), null, new Rect(x, y, w, h), r, r);
        }
    }
}
