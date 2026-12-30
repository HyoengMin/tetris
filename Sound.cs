using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;

public enum Sfx { Move, Rotate, Land, Drop, Hold, Clear1, Clear2, Clear3, Tetris, LevelUp, Over }

// 효과음 파형을 코드로 만들고 winmm으로 재생한다.
// 소리마다 출력을 따로 열어 두므로 여러 소리가 겹쳐도 서로 끊지 않는다.
public class SoundBank : IDisposable
{
    const int Rate = 44100;

    [StructLayout(LayoutKind.Sequential)]
    struct WaveFormat
    {
        public ushort Tag, Channels; public uint Rate, BytesPerSec; public ushort Align, Bits, Extra;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct WaveHdr
    {
        public IntPtr Data; public uint Length, Recorded; public IntPtr User;
        public uint Flags, Loops; public IntPtr Next, Reserved;
    }

    [DllImport("winmm.dll")] static extern int waveOutOpen(out IntPtr h, uint dev, ref WaveFormat f, IntPtr cb, IntPtr inst, uint flags);
    [DllImport("winmm.dll")] static extern int waveOutPrepareHeader(IntPtr h, IntPtr hdr, int size);
    [DllImport("winmm.dll")] static extern int waveOutUnprepareHeader(IntPtr h, IntPtr hdr, int size);
    [DllImport("winmm.dll")] static extern int waveOutWrite(IntPtr h, IntPtr hdr, int size);
    [DllImport("winmm.dll")] static extern int waveOutReset(IntPtr h);
    [DllImport("winmm.dll")] static extern int waveOutClose(IntPtr h);

    class Voice { public IntPtr Out, Hdr, Data; public uint Bytes; }

    static readonly int HdrSize = Marshal.SizeOf(typeof(WaveHdr));
    readonly Dictionary<Sfx, Voice> voices = new Dictionary<Sfx, Voice>();
    readonly BlockingCollection<Sfx> queue = new BlockingCollection<Sfx>();
    readonly Thread worker;
    public volatile bool Muted;
    int retryAt;                                   // 장치 열기에 실패하면 이 시각까지 쉰다
    public int Ready { get { int n = 0; foreach (Voice v in voices.Values) if (v.Out != IntPtr.Zero) n++; return n; } }

    public SoundBank()
    {
        bool device = true;                        // 소리 장치가 없으면 조용히 진행하고, 나중에 다시 시도
        foreach (Sfx s in Enum.GetValues(typeof(Sfx)))
        {
            Voice v = Create(Samples(s));
            if (device) device = Open(v);
            voices[s] = v;
        }
        // 재생 호출이 10ms쯤 걸릴 수 있어 화면이 끊기지 않게 따로 처리
        worker = new Thread(delegate() { foreach (Sfx s in queue.GetConsumingEnumerable()) if (!Muted) PlayNow(s); });
        worker.IsBackground = true;
        worker.Start();
    }

    static Voice Create(short[] pcm)
    {
        Voice v = new Voice { Bytes = (uint)(pcm.Length * 2) };
        v.Data = Marshal.AllocHGlobal(pcm.Length * 2);
        Marshal.Copy(pcm, 0, v.Data, pcm.Length);
        v.Hdr = Marshal.AllocHGlobal(HdrSize);
        return v;
    }

    static bool Open(Voice v)
    {
        WaveFormat f = new WaveFormat { Tag = 1, Channels = 1, Rate = Rate, BytesPerSec = Rate * 2, Align = 2, Bits = 16 };
        if (waveOutOpen(out v.Out, 0xFFFFFFFF, ref f, IntPtr.Zero, IntPtr.Zero, 0) != 0) { v.Out = IntPtr.Zero; return false; }
        Marshal.StructureToPtr(new WaveHdr { Data = v.Data, Length = v.Bytes }, v.Hdr, false);
        waveOutPrepareHeader(v.Out, v.Hdr, HdrSize);
        return true;
    }

    static void Close(Voice v)
    {
        if (v.Out == IntPtr.Zero) return;
        waveOutReset(v.Out);
        waveOutUnprepareHeader(v.Out, v.Hdr, HdrSize);
        waveOutClose(v.Out);
        v.Out = IntPtr.Zero;
    }

    public void Play(Sfx s)
    {
        if (!Muted && !queue.IsAddingCompleted) queue.Add(s);
    }

    public bool PlayNow(Sfx s)
    {
        Voice v;
        if (!voices.TryGetValue(s, out v)) return false;
        lock (v)
        {
            if (v.Out != IntPtr.Zero)
            {
                waveOutReset(v.Out);               // 같은 소리가 울리는 중이면 처음부터 다시
                if (waveOutWrite(v.Out, v.Hdr, HdrSize) == 0) return true;
            }
            // 이어폰을 뽑는 등 장치가 바뀌었으면 다시 연다
            if (retryAt != 0 && Environment.TickCount - retryAt < 0) return false;
            Close(v);
            if (Open(v)) { retryAt = 0; return waveOutWrite(v.Out, v.Hdr, HdrSize) == 0; }
            retryAt = Environment.TickCount + 2000;
            return false;
        }
    }

    public void Stop()
    {
        foreach (Voice v in voices.Values) lock (v) if (v.Out != IntPtr.Zero) waveOutReset(v.Out);
    }

    public void Dispose()
    {
        if (queue.IsAddingCompleted) return;
        queue.CompleteAdding();
        worker.Join();                             // 재생 중인 버퍼를 해제하지 않도록 먼저 끝냄
        foreach (Voice v in voices.Values)
        {
            Close(v);
            Marshal.FreeHGlobal(v.Hdr);
            Marshal.FreeHGlobal(v.Data);
        }
        voices.Clear();
    }

    // ── 파형 만들기 ──
    public static short[] Samples(Sfx s)
    {
        switch (s)
        {
            case Sfx.Move: return Tone(0.035, 0.10, 330, 300);
            case Sfx.Rotate: return Tone(0.06, 0.14, 440, 620);
            case Sfx.Land: return Tone(0.09, 0.30, 170, 90);
            case Sfx.Drop: return Tone(0.13, 0.42, 240, 60);
            case Sfx.Hold: return Notes(0.05, 0.16, 392, 523);
            case Sfx.Clear1: return Notes(0.07, 0.22, 523, 659);
            case Sfx.Clear2: return Notes(0.07, 0.22, 523, 659, 784);
            case Sfx.Clear3: return Notes(0.07, 0.22, 523, 659, 784, 1047);
            case Sfx.Tetris: return Notes(0.08, 0.26, 523, 659, 784, 1047, 1319, 1568);
            case Sfx.LevelUp: return Notes(0.09, 0.20, 784, 988, 1175);
            default: return Notes(0.17, 0.24, 440, 370, 311, 220);
        }
    }

    static short[] Tone(double sec, double vol, double from, double to)
    {
        double[] mix = new double[(int)(Rate * sec)];
        Add(mix, 0, sec, vol, from, to);
        return ToPcm(mix);
    }

    static short[] Notes(double step, double vol, params double[] freqs)
    {
        double ring = step * 2.5;                  // 앞 음의 여운이 다음 음과 겹치도록
        double[] mix = new double[(int)(Rate * (step * (freqs.Length - 1) + ring))];
        for (int i = 0; i < freqs.Length; i++) Add(mix, (int)(Rate * step * i), ring, vol, freqs[i], freqs[i]);
        return ToPcm(mix);
    }

    static void Add(double[] mix, int start, double sec, double vol, double from, double to)
    {
        int n = (int)(Rate * sec);
        double phase = 0;
        for (int i = 0; i < n && start + i < mix.Length; i++)
        {
            double t = i / (double)n;
            phase += 2 * Math.PI * (from + (to - from) * t) / Rate;
            double wave = Math.Sin(phase) + 0.30 * Math.Sin(2 * phase) + 0.12 * Math.Sin(3 * phase);
            double env = Math.Min(1, i / (Rate * 0.003)) * (1 - t) * (1 - t);   // 딸깍 잡음 없이 시작하고 끝남
            mix[start + i] += vol * wave * env;
        }
    }

    static short[] ToPcm(double[] mix)
    {
        short[] pcm = new short[mix.Length];
        for (int i = 0; i < pcm.Length; i++) pcm[i] = (short)(Math.Max(-1, Math.Min(1, mix[i])) * 32000);
        return pcm;
    }
}
