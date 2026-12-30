using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// 외부 라이브러리 없이 돌아가는 테스트. test.bat으로 실행한다.
//   test.bat        기본 테스트
//   test.bat soak   무작위 입력으로 20초 동안 돌리는 점검
public static class Tests
{
    [DllImport("user32.dll")] static extern int GetGuiResources(IntPtr process, int kind);
    [DllImport("winmm.dll")] static extern int waveOutClose(IntPtr h);

    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    static readonly string BestFile = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "tetris-best.txt");
    static readonly string FallbackFile = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "fallback", "tetris-best.txt");
    static int passed, failed;

    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "soak") return Soak(20);

        Section("게임 규칙", Rules);
        Section("줄 지우기", LineClears);
        Section("굳는 시간", Locking);
        Section("줄이 지워지는 동안의 입력", InputWhileClearing);
        Section("키 입력과 화면 전환", Keyboard);
        Section("최고 점수 저장", BestScore);
        Section("효과음", Sounds);
        Section("그리기", Rendering);

        Console.WriteLine();
        Console.WriteLine("통과 " + passed + ", 실패 " + failed);
        return failed == 0 ? 0 : 1;
    }

    // ───────────── 도우미 ─────────────
    static void Section(string name, Action test)
    {
        Console.WriteLine();
        Console.WriteLine("[" + name + "]");
        try { test(); }
        catch (Exception e) { Check(false, "예외 발생: " + (e.InnerException ?? e)); }
    }

    static void Check(bool ok, string name)
    {
        Console.WriteLine((ok ? "  통과  " : "  실패  ") + name);
        if (ok) passed++; else failed++;
    }

    static Game NewGame(int piece) { Game g = new Game(new Random(1)); g.Spawn(piece); return g; }

    static int Filled(Game g) { int n = 0; foreach (int v in g.Board) if (v != 0) n++; return n; }

    static void FillRow(Game g, int row) { for (int x = 0; x < 9; x++) g.Board[row, x] = 1; }

    // 맨 오른쪽 칸만 비운 줄을 만들고 I 조각을 세워 그 칸에 떨어뜨린다
    static void DropIntoRightColumn(Game g)
    {
        g.Spawn(0); g.Rotate(1);
        while (g.Move(1)) { }
        g.HardDrop();
    }

    static object Call(TetrisForm f, string method, params object[] args)
    {
        return typeof(TetrisForm).GetMethod(method, Private).Invoke(f, args);
    }

    // 사용자의 실제 최고 점수 파일을 건드리지 않도록 저장 위치를 테스트 폴더로 바꾼다
    static TetrisForm NewForm()
    {
        TetrisForm f = new TetrisForm();
        FieldInfo fallback = typeof(TetrisForm).GetField("bestFallback", Private);
        if (fallback != null) fallback.SetValue(f, FallbackFile);
        f.Best = 0;
        f.Sound.Muted = true;
        return f;
    }

    static void Down(TetrisForm f, Keys k) { Call(f, "OnKeyDown", new KeyEventArgs(k)); }
    static void Up(TetrisForm f, Keys k) { Call(f, "OnKeyUp", new KeyEventArgs(k)); }
    static void Tap(TetrisForm f, Keys k) { Down(f, k); Up(f, k); }

    // ───────────── 테스트 ─────────────
    static void Rules()
    {
        bool back = true;
        for (int t = 0; t < 7; t++)
        {
            Game r = NewGame(t);
            for (int i = 0; i < 3; i++) r.SoftDrop();
            int x = r.X, y = r.Y;
            for (int i = 0; i < 4; i++) r.Rotate(1);
            if (r.X != x || r.Y != y || r.Rot != 0) back = false;
        }
        Check(back, "모든 조각은 네 번 회전하면 제자리로 온다");

        Game g = NewGame(0);
        g.SoftDrop(); g.SoftDrop(); g.Rotate(1);
        while (g.Move(-1)) { }
        Check(g.Rotate(1), "벽에 붙은 I 조각도 벽차기로 회전한다");

        g = new Game();
        int first = g.Type;
        g.HoldPiece();
        int second = g.Type;
        g.HoldPiece();
        Check(g.Hold == first && g.Type == second, "보관은 조각마다 한 번만 된다");

        bool fair = true;
        Game bag = new Game(new Random(3));
        List<int> order = new List<int>();
        order.Add(bag.Type);
        MethodInfo take = typeof(Game).GetMethod("TakeNext", Private);
        while (order.Count < 14) order.Add((int)take.Invoke(bag, null));
        for (int b = 0; b < 2; b++) if (new HashSet<int>(order.GetRange(b * 7, 7)).Count != 7) fair = false;
        Check(fair, "7개마다 모든 조각이 한 번씩 나온다");

        Random rnd = new Random(5);
        bool ends = true;
        for (int n = 0; n < 200; n++)
        {
            g = new Game(new Random(n));
            for (int i = 0; i < 100000 && !g.Over; i++) { RandomMove(g, rnd); g.Update(0.05); }
            if (!g.Over) ends = false;
        }
        Check(ends, "무작위로 200판을 해도 정상적으로 끝난다");
    }

    static void RandomMove(Game g, Random r)
    {
        switch (r.Next(7))
        {
            case 0: g.Move(-1); break;
            case 1: g.Move(1); break;
            case 2: g.Rotate(1); break;
            case 3: g.Rotate(-1); break;
            case 4: g.HardDrop(); break;
            case 5: g.HoldPiece(); break;
            default: g.SoftDrop(); break;
        }
    }

    static void LineClears()
    {
        int[] points = { 0, 100, 300, 500, 800 };
        for (int n = 1; n <= 4; n++)
        {
            Game g = new Game(new Random(1));
            for (int i = 0; i < n; i++) FillRow(g, 23 - i);
            g.Spawn(0); g.Rotate(1);
            while (g.Move(1)) { }
            int drop = (g.GhostY() - g.Y) * 2, score = g.Score;
            g.HardDrop();
            Check(g.Lines == n && g.Score - score == points[n] + drop, n + "줄을 지우면 " + points[n] + "점");
        }

        Game split = new Game(new Random(1));
        FillRow(split, 21); FillRow(split, 23);
        split.Board[22, 0] = 2; split.Board[20, 1] = 4;
        DropIntoRightColumn(split);
        split.Update(0.3);
        Check(split.Lines == 2 && split.Board[23, 0] == 2 && split.Board[22, 1] == 4 && Filled(split) == 4, "떨어진 두 줄을 지워도 나머지가 제자리로 내려온다");

        int bad = 0;
        Random r = new Random(4);
        for (int k = 0; k < 5000; k++)
        {
            Game g = new Game(new Random(k));
            g.Lines = r.Next(200); g.Level = g.Lines / 10 + 1;
            int full = r.Next(1, 5);
            for (int y = 16; y < 24; y++)
                for (int x = 0; x < 9; x++) g.Board[y, x] = y >= 24 - full || (x > 0 && r.Next(2) == 0) ? r.Next(1, 8) : 0;
            int before = Filled(g), lines = g.Lines;
            DropIntoRightColumn(g);
            for (int i = 0; i < 10 && g.Clearing.Count > 0; i++) g.Update(0.05);
            if (Filled(g) != before + 4 - 10 * full || g.Lines != lines + full || g.Level != g.Lines / 10 + 1 || g.Over) bad++;
        }
        Check(bad == 0, "5,000번 지워도 칸 수, 줄 수, 레벨이 맞는다 (오류 " + bad + ")");
    }

    static void Locking()
    {
        Game g = NewGame(2);
        while (g.SoftDrop()) { }
        g.Update(0.4);
        bool early = Filled(g) != 0;
        g.Update(0.2);
        Check(!early && Filled(g) == 4, "바닥에 닿고 0.5초 뒤에 굳는다");

        g = NewGame(2);
        for (int i = 0; i < 10; i++) { g.Move(-1); g.Move(1); }
        while (g.SoftDrop()) { }
        g.Update(0.4); g.Move(1); g.Update(0.2);
        Check(Filled(g) == 0, "공중에서 움직인 횟수는 세지 않는다");

        foreach (int level in new int[] { 1, 20 })
        {
            g = NewGame(2); g.Level = level;
            double t = 0;
            while (Filled(g) == 0 && t < 60) { g.Rotate(1); g.Update(0.05); t += 0.05; if (level == 1) while (g.SoftDrop()) { } }
            Check(t < 30, "레벨 " + level + "에서 회전만으로 계속 버틸 수 없다 (" + t.ToString("0.0") + "초)");
        }

        g = NewGame(2);
        while (g.SoftDrop()) { }
        double s = 0; int d = 1;
        while (Filled(g) == 0 && s < 60) { if (!g.Move(d)) d = -d; g.Update(0.05); s += 0.05; }
        Check(s < 30, "좌우 이동만으로 계속 버틸 수 없다 (" + s.ToString("0.0") + "초)");
    }

    static void InputWhileClearing()
    {
        Game g = new Game(new Random(1));
        FillRow(g, 23); DropIntoRightColumn(g);
        g.Next[0] = 2;
        g.Rotate(1); g.Move(-1); g.Update(0.3);
        Check(g.Rot == 1 && g.X == 2, "이동과 회전이 다음 조각에 적용된다");

        g = new Game(new Random(1));
        FillRow(g, 23); DropIntoRightColumn(g);
        g.Next[0] = 2;
        g.HoldPiece(); g.Update(0.3);
        Check(g.Hold == 2, "보관이 다음 조각에 적용된다");
    }

    static void Keyboard()
    {
        using (TetrisForm f = NewForm())
        {
            Tap(f, Keys.Enter);
            Check(f.State == TetrisForm.Screen_.Playing, "Enter로 시작한다");
            int x = f.G.X;
            Tap(f, Keys.Left);
            Check(f.G.X == x - 1, "왼쪽 키로 한 칸 움직인다");

            // 윈도우는 키를 누르고 있으면 KeyUp 없이 KeyDown을 반복해서 보낸다
            for (int i = 0; i < 9; i++) Down(f, Keys.P);
            Up(f, Keys.P);
            Check(f.State == TetrisForm.Screen_.Paused, "P를 길게 눌러도 일시정지가 유지된다");
            if (f.State == TetrisForm.Screen_.Paused) Tap(f, Keys.P);
            Check(f.State == TetrisForm.Screen_.Playing, "P를 다시 누르면 계속한다");

            Down(f, Keys.R);
            Game started = f.G;
            for (int i = 0; i < 9; i++) Down(f, Keys.R);
            Up(f, Keys.R);
            Check(f.G == started, "R을 길게 눌러도 한 번만 새로 시작한다");

            Down(f, Keys.Left); Tap(f, Keys.P); Up(f, Keys.Left); Tap(f, Keys.P);
            Check((int)typeof(TetrisForm).GetField("dir", Private).GetValue(f) == 0, "일시정지 중에 키를 떼면 이동이 멈춘다");

            Call(f, "OnDeactivate", EventArgs.Empty);
            Check(f.State == TetrisForm.Screen_.Paused, "다른 창으로 가면 일시정지된다");

            f.Sound.Muted = false;
            Tap(f, Keys.M);
            bool muted = f.Sound.Muted;
            Tap(f, Keys.M);
            Check(muted && !f.Sound.Muted, "M으로 소리를 끄고 켠다");
            f.Sound.Muted = true;

            Tap(f, Keys.Enter);
            for (int i = 0; i < 40 && !f.G.Over; i++) { Tap(f, Keys.Space); f.G.Update(0.3); }
            Check(f.State == TetrisForm.Screen_.Over, "끝까지 쌓이면 게임 오버가 된다");
        }
    }

    static void ClearBestFiles()
    {
        if (File.Exists(BestFile)) { File.SetAttributes(BestFile, FileAttributes.Normal); File.Delete(BestFile); }
        if (File.Exists(FallbackFile)) File.Delete(FallbackFile);
    }

    static void BestScore()
    {
        ClearBestFiles();
        try
        {
            using (TetrisForm a = NewForm())
            using (TetrisForm b = NewForm())
            {
                b.G.Score = 500; Call(b, "SaveBest");
                a.G.Score = 200; Call(a, "SaveBest");
                Check(File.ReadAllText(BestFile).Trim() == "500", "창이 두 개여도 높은 점수가 남는다");

                File.SetAttributes(BestFile, FileAttributes.ReadOnly);
                a.G.Score = 900; Call(a, "SaveBest");
                Check(File.Exists(FallbackFile) && File.ReadAllText(FallbackFile).Trim() == "900", "실행 폴더에 쓸 수 없으면 다른 곳에 저장한다");
                File.SetAttributes(BestFile, FileAttributes.Normal);

                File.WriteAllText(BestFile, "깨진 내용");
                using (TetrisForm c = NewForm()) Check(true, "점수 파일이 깨져도 실행된다");
            }
        }
        finally { ClearBestFiles(); }
    }

    static List<Sfx> SoundsFor(int rows, int lines)
    {
        Game g = new Game(new Random(1));
        g.Lines = lines; g.Level = lines / 10 + 1;
        for (int i = 0; i < rows; i++) FillRow(g, 23 - i);
        g.Spawn(0); g.Rotate(1);
        while (g.Move(1)) { }
        List<Sfx> heard = new List<Sfx>();
        g.OnSound = heard.Add;
        g.HardDrop();
        return heard;
    }

    static void Sounds()
    {
        bool clean = true;
        foreach (Sfx s in Enum.GetValues(typeof(Sfx)))
        {
            short[] pcm = SoundBank.Samples(s);
            int peak = 0;
            foreach (short v in pcm) peak = Math.Max(peak, Math.Abs((int)v));
            if (peak < 1500 || peak >= 32000 || Math.Abs((int)pcm[pcm.Length - 1]) > 100) clean = false;
        }
        Check(clean, "모든 효과음이 무음이거나 찌그러지지 않고 부드럽게 끝난다");

        Sfx[] clears = { Sfx.Clear1, Sfx.Clear2, Sfx.Clear3, Sfx.Tetris };
        bool right = true;
        for (int n = 1; n <= 4; n++) if (!SoundsFor(n, 0).Contains(clears[n - 1])) right = false;
        Check(right, "지운 줄 수에 맞는 소리가 난다");
        Check(SoundsFor(1, 9).Contains(Sfx.LevelUp) && !SoundsFor(1, 0).Contains(Sfx.LevelUp), "레벨이 오를 때만 레벨 업 소리가 난다");

        using (SoundBank bank = new SoundBank())
        {
            if (bank.Ready == 0) { Console.WriteLine("  건너뜀  소리 장치가 없어 재생은 시험하지 않음"); return; }
            Stopwatch w = Stopwatch.StartNew();
            for (int i = 0; i < 20; i++) bank.Play(Sfx.Move);
            Check(w.ElapsedMilliseconds < 50, "소리를 내도 화면이 멈추지 않는다");

            // 장치가 사라진 상황을 흉내 내려고 출력을 몰래 닫는다
            IDictionary voices = (IDictionary)typeof(SoundBank).GetField("voices", Private).GetValue(bank);
            System.Threading.Thread.Sleep(500);
            foreach (object v in voices.Values) waveOutClose((IntPtr)v.GetType().GetField("Out").GetValue(v));
            Check(bank.PlayNow(Sfx.Move) && bank.PlayNow(Sfx.Rotate), "소리 장치 연결이 끊겨도 다시 연결한다");
            bank.Stop();
        }
    }

    static void Rendering()
    {
        using (TetrisForm f = NewForm())
        {
            Tap(f, Keys.Enter);
            Random r = new Random(3);
            for (int y = 6; y < Game.H; y++) for (int x = 0; x < Game.W; x++) f.G.Board[y, x] = r.Next(1, 8);
            foreach (Size s in new Size[] { new Size(0, 0), new Size(1, 1), new Size(3000, 60), new Size(3840, 2160) })
                using (Bitmap b = new Bitmap(Math.Max(1, s.Width), Math.Max(1, s.Height)))
                using (Graphics g = Graphics.FromImage(b)) f.Render(g, s);
            Check(true, "아주 작거나 큰 창에서도 그려진다");

            IntPtr me = Process.GetCurrentProcess().Handle;
            int before = GetGuiResources(me, 0);
            Size size = new Size(704, 774);
            using (Bitmap b = new Bitmap(size.Width, size.Height))
            using (Graphics g = Graphics.FromImage(b))
                for (int i = 0; i < 300; i++) { g.ResetTransform(); f.Render(g, size); }
            int grown = GetGuiResources(me, 0) - before;
            Check(grown < 20, "300번 그려도 그래픽 자원이 새지 않는다 (" + grown + ")");
        }
    }

    // ───────────── 오래 돌리는 점검 ─────────────
    static int Soak(int seconds)
    {
        Console.WriteLine("무작위 입력으로 " + seconds + "초 동안 점검합니다...");
        Keys[] keys = { Keys.Left, Keys.Right, Keys.Down, Keys.Up, Keys.X, Keys.Z, Keys.Space, Keys.C, Keys.A };
        Keys[] rare = { Keys.P, Keys.R, Keys.M, Keys.Escape };
        Random r = new Random(11);
        Process me = Process.GetCurrentProcess();
        int steps = 0, clears = 0, overs = 0, gdi = 0, handles = 0;
        long memory = 0;
        bool warm = false;
        Size size = new Size(704, 774);
        using (TetrisForm f = NewForm())
        using (Graphics screen = Graphics.FromHwnd(IntPtr.Zero))
        using (BufferedGraphics buffer = BufferedGraphicsManager.Current.Allocate(screen, new Rectangle(Point.Empty, size)))
        {
            Stopwatch w = Stopwatch.StartNew();
            while (w.Elapsed.TotalSeconds < seconds)
            {
                if (!warm && w.Elapsed.TotalSeconds > seconds / 4.0)
                {
                    warm = true; GC.Collect(); me.Refresh();
                    gdi = GetGuiResources(me.Handle, 0); handles = me.HandleCount; memory = me.PrivateMemorySize64;
                }
                TetrisForm.Screen_ was = f.State;
                Keys k = keys[r.Next(keys.Length)];
                if (r.Next(2) == 0) Down(f, k); else Up(f, k);
                if (r.Next(400) == 0) Tap(f, rare[r.Next(rare.Length)]);
                if (r.Next(2000) == 0) Call(f, "OnDeactivate", EventArgs.Empty);
                if (f.State == TetrisForm.Screen_.Playing && f.G.Active && r.Next(40) == 0)
                {
                    FillRow(f.G, 23); f.G.Board[23, 9] = 0;
                    for (int y = 0; y < 23; y++) f.G.Board[y, 9] = 0;
                    f.G.Spawn(0); f.G.Rotate(1);
                    while (f.G.Move(1)) { }
                    int lines = f.G.Lines;
                    f.G.HardDrop();
                    if (f.G.Lines > lines) clears++;
                }
                if (f.State == TetrisForm.Screen_.Playing) f.G.Update(0.03);
                Call(f, "Tick");
                if (was == TetrisForm.Screen_.Playing && f.State == TetrisForm.Screen_.Over) overs++;
                if (f.State != TetrisForm.Screen_.Playing && r.Next(5) == 0) Tap(f, Keys.Enter);
                foreach (int v in f.G.Board) if (v < 0 || v > 7) throw new Exception("잘못된 칸 값 " + v);
                if (steps++ % 4 == 0) { buffer.Graphics.ResetTransform(); f.Render(buffer.Graphics, size); }
            }
            GC.Collect(); me.Refresh();
            gdi = GetGuiResources(me.Handle, 0) - gdi; handles = me.HandleCount - handles;
            memory = (me.PrivateMemorySize64 - memory) / 1024;
        }
        ClearBestFiles();
        Console.WriteLine("단계 " + steps + ", 줄 지우기 " + clears + ", 게임 오버 " + overs);
        Console.WriteLine("그래픽 자원 " + gdi + ", 핸들 " + handles + ", 메모리 " + memory + "KB 증가");
        bool ok = clears > 0 && overs > 0 && gdi < 20 && handles < 50 && memory < 20000;
        Console.WriteLine(ok ? "통과" : "실패");
        return ok ? 0 : 1;
    }
}
