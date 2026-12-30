# 테트리스

브라우저 없이 별도 창으로 실행되는 Windows용 테트리스입니다. C# WinForms로 만들었고 외부 라이브러리를 쓰지 않습니다.

## 빌드와 실행

Windows 10/11에 기본으로 들어 있는 .NET Framework 컴파일러를 사용하므로 따로 설치할 것이 없습니다.

1. `build.bat`을 실행하면 `Tetris.exe`가 만들어집니다.
2. `Tetris.exe`를 실행하고 Enter를 누르면 시작합니다.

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

최고 점수는 실행 파일 옆의 `tetris-best.txt`에 저장됩니다. 그 폴더에 쓸 수 없으면 `%LOCALAPPDATA%\Tetris`에 저장됩니다.

## 개발 기록

만든 과정, 코드 구조, 이어서 작업하는 방법은 [docs/history.md](docs/history.md)에 있습니다.
