using System;
using System.IO;
using System.Threading;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Threading;

namespace TetrisMac
{
    // 맥 버전의 화면과 입력 테스트. 창을 띄우지 않고 돌리므로 Windows에서도 실행된다.
    //   dotnet run --project mac/tests            테스트
    //   dotnet run --project mac/tests -- 폴더    화면 그림도 폴더에 저장
    public static class MacTests
    {
        static int passed, failed;
        static string best, shots;

        static void Check(bool ok, string name)
        {
            Console.WriteLine((ok ? "  통과  " : "  실패  ") + name);
            if (ok) passed++; else failed++;
        }

        static GameWindow Open()
        {
            GameWindow w = new GameWindow(new GameView(best, new SilentSound()));
            w.View.StopClock();                        // 컴퓨터가 느려도 결과가 같도록
            w.Show(); w.View.Focus();
            return w;
        }

        static void Down(GameWindow w, Key k, PhysicalKey p = PhysicalKey.None, RawInputModifiers m = RawInputModifiers.None) { w.KeyPress(k, m, p, null); }
        static void Up(GameWindow w, Key k, PhysicalKey p = PhysicalKey.None) { w.KeyRelease(k, RawInputModifiers.None, p, null); }
        static void Tap(GameWindow w, Key k, PhysicalKey p = PhysicalKey.None) { Down(w, k, p); Up(w, k, p); }

        static bool Shot(GameWindow w, string name)
        {
            w.View.InvalidateVisual();
            Dispatcher.UIThread.RunJobs();
            using (WriteableBitmap b = w.CaptureRenderedFrame())
            {
                if (b == null) return false;
                if (shots != null) b.Save(Path.Combine(shots, name + ".png"));
                return b.PixelSize.Width > 0;
            }
        }

        [STAThread]
        public static int Main(string[] args)
        {
            Console.OutputEncoding = System.Text.Encoding.UTF8;
            if (args.Length > 0) { shots = args[0]; Directory.CreateDirectory(shots); }
            string dir = Path.Combine(Path.GetTempPath(), "tetris-test-" + Guid.NewGuid().ToString("N"));
            best = Path.Combine(dir, "tetris-best.txt");
            AppBuilder.Configure<App>().UseSkia().UseHarfBuzz()
                .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false }).SetupWithoutStarting();
            try { Run(); }
            catch (Exception e) { Check(false, "예외 발생: " + e); }
            finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
            Console.WriteLine("통과 " + passed + ", 실패 " + failed);
            return failed == 0 ? 0 : 1;
        }

        static void Run()
        {
            GameWindow w = Open();
            GameView v = w.View;
            Check(Shot(w, "title"), "시작 화면이 그려진다");
            Tap(w, Key.Enter);
            Check(v.State == GameView.Screen_.Playing, "Enter로 시작한다");

            v.G.Spawn(2);                              // I 조각이면 벽까지 3칸뿐이라 결과가 달라진다
            int x = v.G.X;
            Tap(w, Key.Left);
            Check(v.G.X == x - 1, "왼쪽 키로 한 칸 움직인다");
            Down(w, Key.Right); x = v.G.X;
            for (int i = 0; i < 9; i++) Down(w, Key.Right);
            bool once = v.G.X == x;
            for (int i = 0; i < 40; i++) v.Advance(0.016);
            Check(once && v.G.X >= x + 4, "길게 누르면 정해진 속도로 계속 움직인다");
            Up(w, Key.Right);
            Check(v.Direction == 0, "키를 떼면 이동이 멈춘다");

            // 한글 자판에서는 글자 대신 자판의 위치만 알 수 있는 경우가 있다
            Tap(w, Key.R); v.G.Spawn(2);
            Tap(w, Key.None, PhysicalKey.X); bool cw = v.G.Rot == 1;
            Tap(w, Key.None, PhysicalKey.Z); bool ccw = v.G.Rot == 0;
            Tap(w, Key.None, PhysicalKey.C);
            Check(cw && ccw && v.G.Hold == 2, "한글 자판에서도 X, Z, C가 듣는다");

            for (int i = 0; i < 9; i++) Down(w, Key.P);
            Up(w, Key.P);
            Check(v.State == GameView.Screen_.Paused && Shot(w, "paused"), "P를 길게 눌러도 일시정지가 유지된다");
            Tap(w, Key.P);
            Game g = null;
            for (int i = 0; i < 9; i++) { Down(w, Key.R); if (g == null) g = v.G; }
            Up(w, Key.R);
            Check(v.G == g, "R을 길게 눌러도 한 번만 새로 시작한다");

            Down(w, Key.Left);
            Down(w, Key.LWin); Down(w, Key.Q, PhysicalKey.Q, RawInputModifiers.Meta);
            Check(v.Direction == 0, "Cmd를 누르면 누르고 있던 키가 풀린다");
            v.LoseFocus();
            Check(v.State == GameView.Screen_.Paused, "다른 창으로 가면 일시정지된다");
            Tap(w, Key.P);
            Tap(w, Key.M); bool muted = v.Sound.Muted; Tap(w, Key.M);
            Check(muted && !v.Sound.Muted, "M으로 소리를 끄고 켠다");

            Random r = new Random(3);
            for (int y = 14; y < Game.H; y++) for (int c = 0; c < Game.W; c++) v.G.Board[y, c] = c == 9 || r.Next(4) == 0 ? 0 : r.Next(1, 8);
            for (int c = 0; c < 9; c++) v.G.Board[23, c] = 1 + c % 7;
            Tap(w, Key.C); v.G.Score = 1234567;
            Check(Shot(w, "playing"), "게임 화면이 그려진다");
            foreach (Size s in new Size[] { new Size(400, 460), new Size(1600, 500), new Size(2560, 1440) })
            {
                w.Width = s.Width; w.Height = s.Height;
                if (!Shot(w, "size-" + s.Width)) Check(false, "크기 " + s);
            }
            for (int i = 0; i < 60 && v.State == GameView.Screen_.Playing; i++) { Tap(w, Key.Space); v.Advance(0.1); v.Advance(0.1); v.Advance(0.1); }
            Check(v.State == GameView.Screen_.Over && Shot(w, "over"), "끝까지 쌓이면 게임 오버가 된다");
            Check(File.Exists(best) && File.ReadAllText(best) == v.Best.ToString() && v.Best >= 1234567, "최고 점수가 저장된다");
            w.Close();

            w = Open();
            Check(w.View.Best == v.Best, "다시 켜면 최고 점수를 불러온다");
            File.WriteAllText(best, "99999999");
            w.View.G.Score = 5000000; w.View.SaveBest();
            Check(File.ReadAllText(best) == "99999999", "다른 창의 더 높은 점수를 덮어쓰지 않는다");
            w.Close();

            using (GameSound s = GameSound.Create())
            {
                if (s is SilentSound) { Console.WriteLine("  건너뜀  소리 장치를 쓸 수 없음"); return; }
                MacSound mac = s as MacSound;
                if (mac != null)
                {
                    bool all = true;
                    foreach (Sfx x2 in Enum.GetValues(typeof(Sfx))) { if (!mac.PlayNow(x2)) all = false; Thread.Sleep(30); }
                    Check(all, "맥 소리 장치로 모든 효과음을 재생한다");
                }
                else { s.Play(Sfx.Move); Console.WriteLine("  건너뜀  맥 소리 재생은 맥에서만 시험할 수 있음"); }
            }
        }
    }
}
