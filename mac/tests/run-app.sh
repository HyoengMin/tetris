#!/bin/bash
# 만들어진 앱을 실제 맥에서 열어 본다. 사용법: run-app.sh 압축파일 이름 [unsealed]
# unsealed: Windows에서 만들어 앱 전체 서명이 없는 파일
# 결과는 로그인 없이도 볼 수 있게 GitHub 주석으로 남긴다.
fail=0; name=$2
note() { local m="${2//'%'/%25}"; m="${m//$'\r'/}"; echo "::$3 title=$name $1::${m//$'\n'/%0A}"; }
ok() { note "$1" "${2:-정상}" notice; }
bad() { note "$1" "$2" error; fail=1; }
app=run/Tetris.app; exe=Tetris.app/Contents/MacOS/Tetris
rm -rf run; mkdir -p run shots; tar -xzf "$1" -C run || { bad "압축" "풀 수 없음"; exit 1; }

out=$(codesign --verify --deep --strict --verbose=2 $app 2>&1) && ok "서명" || { [ "$3" = unsealed ] && ok "서명" "앱 전체 서명 없음: $out" || bad "서명" "$out"; }

# 화면 그림에서 게임 배경색과 조각 색이 차지하는 비율(천분율)
colors() {
  sips -s format bmp "$1" --out /tmp/s.bmp >/dev/null 2>&1 && python3 - <<'P'
import struct
b=open('/tmp/s.bmp','rb').read(); o,=struct.unpack('<I',b[10:14]); w,h=struct.unpack('<ii',b[18:26]); n=struct.unpack('<H',b[28:30])[0]//8
row=(w*n+3)//4*4; near=lambda p,c:all(abs(p[2-i]-c[i])<22 for i in range(3))
C={'bg':(38,30,48),'well':(20,15,27),'I':(64,201,224),'O':(247,201,72),'T':(178,102,222),'S':(104,200,92),'Z':(235,80,84),'J':(74,120,232),'L':(244,144,56)}
k={c:0 for c in C}; t=0
for y in range(0,abs(h),4):
    for x in range(0,w,4):
        p=b[o+y*row+x*n:o+y*row+x*n+3]; t+=1
        for c in C:
            if near(p,C[c]): k[c]+=1; break
print(w,abs(h),{c:round(1000*v/t,1) for c,v in k.items()})
P
}

open $app 2>/tmp/open.txt || bad "열기" "$(cat /tmp/open.txt)"
sleep 10
if pgrep -f $exe >/dev/null; then ok "실행" "10초 뒤에도 실행 중"
else bad "실행" "바로 꺼짐: $( (run/$exe & p=$!; sleep 5; kill $p) 2>&1 | head -c 2500)"; fi
screencapture -x "shots/$name-title.png" && ok "시작 화면" "$(colors "shots/$name-title.png" 2>&1)"
key=$( (osascript -e 'tell application "System Events" to key code 36' & p=$!; (sleep 8; kill $p) 2>/dev/null & wait $p) 2>&1)
sleep 3
screencapture -x "shots/$name-playing.png" && ok "Enter를 누른 뒤" "$(colors "shots/$name-playing.png" 2>&1) $key"
q=$( (osascript -e 'tell application id "io.github.hyoengmin.tetris" to quit' & p=$!; (sleep 8; kill $p) 2>/dev/null & wait $p) 2>&1)
sleep 3
if pgrep -f $exe >/dev/null; then bad "종료" "종료 요청 뒤에도 실행 중: $q"; pkill -f $exe; else ok "종료" "$q"; fi
crash=$(find ~/Library/Logs/DiagnosticReports -name '*etris*' 2>/dev/null | head -1)
[ -n "$crash" ] && bad "비정상 종료 기록" "$(head -c 3000 "$crash")"
exit $fail
