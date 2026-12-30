# 테트리스

브라우저 없이 별도 창으로 실행되는 테트리스입니다. Windows 버전은 C# WinForms로 만들어 외부 라이브러리를 쓰지 않고, 맥 버전은 Avalonia로 만들었습니다.

## 빌드와 실행 (Windows)

Windows 10/11에 기본으로 들어 있는 .NET Framework 컴파일러를 사용하므로 따로 설치할 것이 없습니다.

1. `build.bat`을 실행하면 `Tetris.exe`가 만들어집니다.
2. `Tetris.exe`를 실행하고 Enter를 누르면 시작합니다.

## 맥에서 실행

macOS 14 이상을 권장합니다. 맥에 따로 설치할 것은 없습니다.

1. 맥에 맞는 파일을 받아 더블 클릭해 압축을 풉니다. M1 이후 맥은 [Tetris-mac-apple-silicon.tar.gz](https://github.com/HyoengMin/tetris/releases/latest/download/Tetris-mac-apple-silicon.tar.gz), 인텔 맥은 [Tetris-mac-intel.tar.gz](https://github.com/HyoengMin/tetris/releases/latest/download/Tetris-mac-intel.tar.gz)입니다.
2. `Tetris.app`을 응용 프로그램 폴더로 옮깁니다.
3. Apple 개발자 인증이 없는 앱이라 처음에는 막힙니다. 터미널에서 아래 명령을 한 번 실행한 뒤 엽니다.

   ```sh
   xattr -dr com.apple.quarantine /Applications/Tetris.app
   ```

앱을 직접 만들려면 [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)가 필요합니다. Windows에서는 `build-mac.bat`, 맥에서는 `dotnet run mac/pack.cs`를 실행하면 `mac/dist`에 만들어집니다.

## 조작

| 키 | 동작 |
|---|---|
| ← → | 이동 |
| ↓ | 빨리 내리기 |
| ↑ / X | 회전 |
| Z | 반대 회전 |
| Space | 바로 놓기 |
| C | 조각 보관 |
| P / Esc | 일시정지 |
| R | 새 게임 |
| M | 소리 끄기 / 켜기 |

최고 점수는 실행 파일 옆의 `tetris-best.txt`에 저장됩니다. 그 폴더에 쓸 수 없으면 `%LOCALAPPDATA%\Tetris`에 저장됩니다. 맥에서는 `~/Library/Application Support/Tetris`에 저장됩니다.

## 테스트

| 명령 | 내용 |
|---|---|
| `test.bat` | 규칙, 키 입력, 점수 저장, 효과음, 그리기 테스트 37개 (몇 초) |
| `test.bat soak` | 무작위 입력으로 20초 동안 돌려 멈춤과 메모리 증가를 점검 |
| `dotnet run --project mac/tests` | 맥 버전의 화면, 키 입력, 점수 저장 테스트. Windows에서도 실행되며 소리 재생은 맥에서만 시험 |

## 개발 기록

만든 과정, 코드 구조, 이어서 작업하는 방법은 [docs/history.md](docs/history.md)에 있습니다.
