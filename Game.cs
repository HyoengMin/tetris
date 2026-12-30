using System;
using System.Collections.Generic;
using System.Drawing;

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
