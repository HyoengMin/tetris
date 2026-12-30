// 맥용 Tetris.app을 만들어 mac/dist에 압축한다. Windows와 맥에서 모두 실행된다.
//   dotnet run mac/pack.cs
#:property PublishAot=false
using System.Diagnostics;
using System.Formats.Tar;
using System.IO.Compression;
using System.Runtime.CompilerServices;
using System.Text;

string mac = Path.GetDirectoryName(Here())!;
string dist = Path.Combine(mac, "dist"), dotnet = Environment.GetEnvironmentVariable("DOTNET_EXE") ?? "dotnet";
var targets = new[] { ("osx-arm64", "Tetris-mac-apple-silicon"), ("osx-x64", "Tetris-mac-intel") };
if (Directory.Exists(dist)) Directory.Delete(dist, true);
Directory.CreateDirectory(dist);

int[] codes = await Task.WhenAll(targets.Select(t => Task.Run(() => Pack(t.Item1, t.Item2))));
return codes.Max();

int Pack(string rid, string name)
{
    string work = Path.Combine(mac, "obj", "pack", rid), app = Path.Combine(work, "Tetris.app"), contents = Path.Combine(app, "Contents");
    if (Directory.Exists(app)) Directory.Delete(app, true);
    string exeDir = Path.Combine(contents, "MacOS");
    int code = Run(dotnet, "publish", Path.Combine(mac, "Tetris.Mac.csproj"), "-c", "Release", "-r", rid, "--self-contained",
        "-p:PublishSingleFile=true",   // 따로 놓인 .dll은 압축하면 서명이 사라지므로 실행 파일에 합친다
        "--artifacts-path", Path.Combine(work, "build"), "-o", exeDir, "-v", "q", "--nologo");
    if (code != 0) return code;
    File.WriteAllText(Path.Combine(contents, "Info.plist"), """
        <?xml version="1.0" encoding="UTF-8"?>
        <!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
        <plist version="1.0">
        <dict>
          <key>CFBundleName</key><string>Tetris</string>
          <key>CFBundleDisplayName</key><string>테트리스</string>
          <key>CFBundleIdentifier</key><string>io.github.hyoengmin.tetris</string>
          <key>CFBundleExecutable</key><string>Tetris</string>
          <key>CFBundlePackageType</key><string>APPL</string>
          <key>CFBundleShortVersionString</key><string>1.2.0</string>
          <key>CFBundleVersion</key><string>1.2.0</string>
          <key>LSApplicationCategoryType</key><string>public.app-category.puzzle-games</string>
          <key>NSHighResolutionCapable</key><true/>
        </dict>
        </plist>

        """.ReplaceLineEndings("\n"), new UTF8Encoding(false));
    if (OperatingSystem.IsMacOS())   // 앱 전체 서명은 맥에서만 할 수 있다
    {
        code = Run("codesign", "--force", "--deep", "--sign", "-", app);
        if (code != 0) return code;
    }

    // Windows에는 실행 권한이 없으므로 압축할 때 직접 넣는다
    string file = Path.Combine(dist, name + ".tar.gz");
    using (var gz = new GZipStream(File.Create(file), CompressionLevel.SmallestSize))
    using (var tar = new TarWriter(gz, TarEntryFormat.Pax))
    {
        const UnixFileMode read = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead;
        const UnixFileMode run = read | UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute;
        tar.WriteEntry(new PaxTarEntry(TarEntryType.Directory, "Tetris.app/") { Mode = run });
        foreach (string p in Directory.EnumerateFileSystemEntries(app, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            string rel = Path.GetRelativePath(work, p).Replace('\\', '/');
            if (Directory.Exists(p)) { tar.WriteEntry(new PaxTarEntry(TarEntryType.Directory, rel + "/") { Mode = run }); continue; }
            using var data = File.OpenRead(p);
            bool exec = rel == "Tetris.app/Contents/MacOS/Tetris" || rel.EndsWith(".dylib") || !Path.HasExtension(rel);
            tar.WriteEntry(new PaxTarEntry(TarEntryType.RegularFile, rel) { Mode = exec ? run : read, DataStream = data });
        }
    }
    Console.WriteLine($"{file} ({new FileInfo(file).Length / 1048576}MB)");
    return 0;
}

static int Run(string exe, params string[] args)
{
    using var p = Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = false })!;
    p.WaitForExit();
    return p.ExitCode;
}

static string Here([CallerFilePath] string path = "") => path;
