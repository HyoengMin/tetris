using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;

namespace TetrisMac
{
    public abstract class GameSound : IDisposable
    {
        public abstract bool Muted { get; set; }
        public abstract void Play(Sfx s);
        public abstract void Stop();
        public abstract void Dispose();

        // 소리를 쓸 수 없어도 게임은 계속되어야 한다
        public static GameSound Create()
        {
            try
            {
                if (OperatingSystem.IsMacOS()) return new MacSound();
                if (OperatingSystem.IsWindows()) return new WindowsSound();
            }
            catch (Exception e) { Console.Error.WriteLine("소리를 사용할 수 없습니다: " + e.Message); }
            return new SilentSound();
        }
    }

    public class SilentSound : GameSound
    {
        public override bool Muted { get; set; }
        public override void Play(Sfx s) { }
        public override void Stop() { }
        public override void Dispose() { }
    }

    // Windows에서 맥 버전을 시험할 때 쓴다
    public class WindowsSound : GameSound
    {
        readonly SoundBank bank = new SoundBank();
        public override bool Muted { get { return bank.Muted; } set { bank.Muted = value; } }
        public override void Play(Sfx s) { bank.Play(s); }
        public override void Stop() { bank.Stop(); }
        public override void Dispose() { bank.Dispose(); }
    }

    // 맥에 들어 있는 AudioToolbox로 재생한다. 소리마다 큐를 따로 두어 겹쳐도 서로 끊지 않는다.
    // 기본 출력 장치가 바뀌면 AudioQueue가 알아서 따라간다.
    public class MacSound : GameSound
    {
        const string Lib = "/System/Library/Frameworks/AudioToolbox.framework/AudioToolbox";

        [StructLayout(LayoutKind.Sequential)]
        struct Format
        {
            public double Rate;
            public uint Id, Flags, BytesPerPacket, FramesPerPacket, BytesPerFrame, Channels, Bits, Reserved;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct Buffer { public uint Capacity; public IntPtr Data; public uint Size; public IntPtr User; }

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        delegate void Done(IntPtr user, IntPtr queue, IntPtr buffer);

        [DllImport(Lib)] static extern int AudioQueueNewOutput(ref Format f, Done done, IntPtr user, IntPtr loop, IntPtr mode, uint flags, out IntPtr queue);
        [DllImport(Lib)] static extern int AudioQueueAllocateBuffer(IntPtr queue, uint size, out IntPtr buffer);
        [DllImport(Lib)] static extern int AudioQueueEnqueueBuffer(IntPtr queue, IntPtr buffer, uint packets, IntPtr desc);
        [DllImport(Lib)] static extern int AudioQueueStart(IntPtr queue, IntPtr time);
        [DllImport(Lib)] static extern int AudioQueueStop(IntPtr queue, byte immediate);
        [DllImport(Lib)] static extern int AudioQueueDispose(IntPtr queue, byte immediate);

        class Voice { public IntPtr Queue, Buffer; }

        static readonly Done OnDone = delegate { };    // 네이티브 쪽에서 부르므로 GC되지 않게 잡아 둔다
        readonly Dictionary<Sfx, Voice> voices = new Dictionary<Sfx, Voice>();
        readonly BlockingCollection<Sfx> work = new BlockingCollection<Sfx>();
        readonly Thread worker;
        volatile bool muted;

        public override bool Muted { get { return muted; } set { muted = value; } }

        public MacSound()
        {
            foreach (Sfx s in Enum.GetValues(typeof(Sfx))) voices[s] = Open(SoundBank.Samples(s));
            worker = new Thread(delegate() { foreach (Sfx s in work.GetConsumingEnumerable()) if (!muted) PlayNow(s); });
            worker.IsBackground = true;
            worker.Start();
        }

        static void Check(int status, string what)
        {
            if (status != 0) throw new InvalidOperationException(what + " 오류 " + status);
        }

        static Voice Open(short[] pcm)
        {
            Format f = new Format
            {
                Rate = 44100, Id = 0x6C70636D /* lpcm */, Flags = 4 | 8 /* 부호 있는 정수, 빈틈 없음 */,
                BytesPerPacket = 2, FramesPerPacket = 1, BytesPerFrame = 2, Channels = 1, Bits = 16
            };
            Voice v = new Voice();
            Check(AudioQueueNewOutput(ref f, OnDone, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 0, out v.Queue), "AudioQueueNewOutput");
            Check(AudioQueueAllocateBuffer(v.Queue, (uint)(pcm.Length * 2), out v.Buffer), "AudioQueueAllocateBuffer");
            Buffer b = Marshal.PtrToStructure<Buffer>(v.Buffer);
            Marshal.Copy(pcm, 0, b.Data, pcm.Length);
            Marshal.WriteInt32(v.Buffer, (int)Marshal.OffsetOf<Buffer>("Size"), pcm.Length * 2);
            return v;
        }

        public override void Play(Sfx s) { if (!muted && !work.IsAddingCompleted) work.Add(s); }

        public bool PlayNow(Sfx s)
        {
            Voice v = voices[s];
            lock (v)
            {
                AudioQueueStop(v.Queue, 1);            // 같은 소리가 울리는 중이면 처음부터 다시
                return AudioQueueEnqueueBuffer(v.Queue, v.Buffer, 0, IntPtr.Zero) == 0
                    && AudioQueueStart(v.Queue, IntPtr.Zero) == 0;
            }
        }

        public override void Stop() { foreach (Voice v in voices.Values) lock (v) AudioQueueStop(v.Queue, 1); }

        public override void Dispose()
        {
            if (work.IsAddingCompleted) return;
            work.CompleteAdding();
            worker.Join();
            foreach (Voice v in voices.Values) AudioQueueDispose(v.Queue, 1);
        }
    }
}
