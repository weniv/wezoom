# wezoom

화면 확대·그리기 (Windows). 손에 익은 단축키로 쓰고, **녹화할 때도 어긋나지 않게** 만들었다.

| 키 | 기능 |
| --- | --- |
| **Ctrl+1** | 확대 — 휠·↑↓ 배율, 마우스로 둘러보기, 클릭하면 그 화면에 그리기, Esc·오른쪽 클릭으로 끝 |
| **Ctrl+2** | 그리기 — 드래그 펜, Shift 직선, Ctrl 네모, Tab 동그라미, Ctrl+Shift 화살표, R G B O Y P 색, Shift+색 형광펜, E 지우기, W/K 흰·검은 판, Ctrl+Z, Ctrl+C 복사, Ctrl+S 저장 |
| **T** (그리기 중) | 글자 — 한글 입력기 조합까지 제자리에 그린다. 휠·↑↓ 크기, Tab 글꼴, Shift+T 오른쪽 맞춤 |
| **Ctrl+3** | 휴식 타이머 |
| **Ctrl+4** | 라이브 확대 — 화면이 움직이는 채로 확대, 클릭은 아래 프로그램으로. Ctrl+↑↓ 배율 |

AI(Claude Code·Desktop)가 이 기능들을 대신 쓰게 하는 [AI 연결](#ai-연결-mcp)도 있다. 단축키는 설정에서 바꾸거나 끌 수 있다. 알림 영역(트레이)에서 기다리고, 아이콘을 두 번 누르면 설정·사용법이 열린다.

## 녹화할 때 어긋나지 않는 이유

화면을 확대한 채 녹화하면 녹화 프로그램이 그리는 마우스 강조·클릭 효과가 확대 화면의 내용과 어긋나곤 했다.
녹화 프로그램은 **실제 커서 위치**에 효과를 그리는데, 확대 화면에서 그 자리에 보이는 내용이 실제로 그 자리의 내용이 아니기 때문이다.

- wezoom은 "커서 고정" 비례 확대로 그린다: 원점 = 커서 × (1 − 1/배율). 그러면 확대 화면에서 실제 커서 아래 보이는 내용이
  확대 전 그 자리의 내용과 늘 같다. 확대·축소 애니메이션 중에도, 그리기로 넘어갈 때도, 라이브 확대에서도 같다.
- 시스템 커서를 숨기고 가짜 커서를 그리지 않는다(그리기 때는 펜 굵기만 한 진짜 커서).
- 정지 확대·그리기 창은 보통의 불투명 창이라 GDI·DXGI·WGC 어느 방식의 녹화에도 찍힌다.
- 모든 좌표를 실제 픽셀로 계산한다(모니터별 DPI 인식 v2). 125%·150% 배율, 여러 모니터에서도 같다.
- Windows 돋보기의 전체 화면 변환(커서·입력 좌표를 바꾼다)은 쓰지 않는다. 라이브 확대는 창 안의 돋보기 컨트롤로 그린다.

자체 시험이 무작위 커서·배율 320가지에서 "확대 화면의 커서 픽셀 = 원본의 커서 픽셀"을 확인한다.

## AI 연결 (MCP)

Claude Code·Claude Desktop 같은 AI가 wezoom을 직접 쓸 수 있다. 화면을 녹화하는 동안 AI가 대본의 말에 맞춰 정확한 자리를 확대하고, 그 위에 네모·화살표·글자를 그리고 지운다. 사람이 Ctrl+1·Ctrl+2로 하던 일을 AI가 정확한 좌표와 시각에 한다. 확대는 같은 "커서 고정" 방식이고 화면은 불투명 창이라, 위 "녹화할 때 어긋나지 않는 이유"가 그대로 지켜진다.

**연결:** 알림 영역 아이콘 오른쪽 클릭 → **AI 연결** → "Claude Code에 연결" / "Claude Desktop에 연결" / "연결 끊기" (설정 창의 'AI 연결' 탭도 같다).
- Claude Code: `claude mcp add-json --scope user wezoom '{"type":"stdio","command":"<wezoom.exe>","args":["--mcp"],"env":{}}'`를 대신 실행한다. claude를 못 찾거나 실패하면 Claude Code 대화창에 붙여 넣을 등록 요청을 클립보드에 넣는다.
- Claude Desktop: `claude_desktop_config.json`의 `mcpServers.wezoom`만 넣고 뺀다(다른 항목은 그대로, `.wezoom-backup`을 남김). 연결한 뒤 Claude Desktop을 다시 켠다.
- 연결하면 이 exe의 위치를 AI에 알리므로, 폴더를 옮기거나 새 버전을 설치한 뒤에는 다시 연결한다.

**동작:** `wezoom.exe --mcp`는 표준 입출력 MCP 서버(JSON-RPC 한 줄에 한 메시지, BOM 없는 UTF-8)다. 직접 일하지 않고, 알림 영역에 떠 있는 wezoom에 이름 있는 파이프로 요청을 넘긴다(지금 사용자만 열 수 있다). wezoom이 꺼져 있으면 알림 영역 모드로 켜고 최대 10초 기다린다. 앱은 사람이 단축키로 하는 것과 같은 코드로 실행한다.

좌표는 모두 **가상 화면의 실제 픽셀**이다(모니터 경계는 `screens`가 알려 준다). 확대 중이어도 도형 좌표는 **확대 전 원래 화면 기준**이다: 원래 화면의 점 p는 확대된 화면의 `(p − 원점) × 배율`에 그려진다. 선 굵기·글자 크기만 화면에 보이는 그대로의 픽셀이다.

| 도구 | 하는 일 | 돌려주는 것 |
| --- | --- | --- |
| `screens` | 모니터 목록과 지금 상태 | 모니터별 `x y width height scale primary`, 상태(`mode` none·zoom·draw·live, 배율, 도형 수) |
| `zoom {x, y, level?, animate?}` | (x, y) 자리를 커서 고정 방식으로 확대(커서를 그 자리로 옮김, Ctrl+1과 같은 길). 다시 부르면 자리·배율을 바꿈(그리기 중이면 그림은 지워짐) | 확대한 자리·배율·상태. 애니메이션이 끝난 뒤에 답한다 |
| `live_zoom {level?, x?, y?, off?}` | 라이브 확대(Ctrl+4)를 켜고 배율을 바꾸고 끔. 실제 커서를 따라다님 | 상태 |
| `draw {shapes}` | 그리기 화면(확대 중이면 확대 화면 위)에 그린다. 도형 `box` `ellipse`(x y w h) · `arrow` `line`(x1 y1 x2 y2) · `pen`(points) · `highlight`(x y w h 또는 x1 y1 x2 y2) · `text`(text x y size align). `color`(red green blue orange yellow pink 또는 #RRGGBB), `size` | 그린 개수와 상태. 하나라도 틀리면 아무것도 그리지 않고 어느 도형이 왜 틀렸는지 알림 |
| `clear` | 그린 것 지우기(E) | 지운 개수 |
| `end` | 확대·그리기·라이브 확대를 끝내고 원래 화면으로(Esc) | 안내 글 |
| `snapshot` | 지금 보이는 화면(확대·그림 포함) | PNG 그림(긴 변 1568px 안, 줄인 비율은 글로) + 상태 |

시험은 `WEZOOM_DATA`가 있으면 단축키·트레이 아이콘·첫 실행 설정 창을 쓰지 않고 파이프·뮤텍스 이름을 따로 쓴다.

## 글꼴

함께 들어 있는 무료 글꼴(모두 SIL OFL 1.1, 원본 그대로, exe 안에 들어 있다): 나눔스퀘어 네오, 나눔손글씨 펜, 페이퍼로지,
나눔명조, D2Coding. 이 PC에 설치된 글꼴도 모두 고를 수 있다(한글 글꼴 먼저). ★로 고른 '자주 쓰는 글꼴'은 그리기 중 Tab·F로 돌려 쓴다.
고지문은 [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt), 원문은 `licenses\`.

## 빌드

윈도우 내장 `csc.exe`(.NET Framework 4.x, C# 5)로 빌드하는 단일 exe다.

| 할 일 | 명령 |
| --- | --- |
| 빌드 | `빌드.bat` → `wezoom.exe` |
| 시험 | `wezoom.exe -selftest <결과 폴더>` — 창을 띄우지 않고 확대 계산·그리기·글자·설정을 확인하고 그림을 남긴다. 끝에는 `--mcp`를 시험 모드로 실제로 띄워 JSON-RPC를 주고받고(initialize → tools/list → screens → zoom → draw → snapshot → end), 연결 코드는 가짜 설정 폴더(`CLAUDE_CONFIG_DIR`·임시 Desktop 설정)로 본다 (약 15초) |
| 출시 | `tools\release.ps1` → 자체 시험 → 서명한 `dist\wezoom-<버전>-windows-setup.exe`·`-portable.exe` |

`WEZOOM_DATA=<폴더>`를 주면 시험 모드다(설정을 그 폴더에, 자동 실행 등록을 건드리지 않음, 시험 메시지 `wezoom_test_v1`을 받는다).
버전은 `src\Core.cs`의 `App.Version`과 assembly 버전 세 줄. 출시본은 [weniv/wenote-releases](https://github.com/weniv/wenote-releases/releases)에 `wezoom-v<버전>` 태그로 올린다.

## 파일

- `src\Core.cs` 공통·Win32·설정·단축키·글꼴·화면 버퍼·확대 계산
- `src\Overlay.cs` 확대·그리기·글자 화면
- `src\Tools.cs` 휴식 타이머·라이브 확대
- `src\SettingsForm.cs` 설정 창·사용법
- `src\Program.cs` 트레이·전역 단축키·시작
- `src\Api.cs` AI 연결의 앱 쪽(도구 실행) · `src\Mcp.cs` `--mcp` 서버와 파이프 · `src\Connect.cs` Claude Code·Desktop 연결 · `src\Json.cs` 작은 JSON
- `src\SelfTest.cs` 자체 시험
- `src\Install.cs`, `src\Setup.cs` 관리자 권한 없는 설치 파일과 지우기
- `assets\` 아이콘 (원본 `icon.svg` → `python tools\make-icon.py wezoom`)

## 데이터는 어디로 가나

설치판은 화면을 위니브 서버로 보내지 않고, 사용 통계나 오류 보고도 보내지 않습니다. 앱 스스로 인터넷에 접속하지 않습니다.

Claude나 ChatGPT 같은 AI를 연결하면, AI가 읽은 내용은 그 AI 회사로 전달됩니다. 연결하지 않으면 가지 않습니다.

## 라이선스

[MIT](LICENSE)입니다. 개인과 회사 모두 무료로 쓰고, 고치고, 나눠 줄 수 있습니다.

함께 들어간 라이브러리·글꼴·프로그램에는 각자의 라이선스가 적용됩니다: [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt).
`wezoom`·`WENIV` 이름과 로고는 MIT에 포함되지 않습니다. 고친 판을 나눠 줄 때는 다른 이름을 써 주세요.
