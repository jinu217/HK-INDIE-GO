# 온라인 이스케이프 디버그 방장

Windows Development Build를 일반 플레이와 별도 프로세스로 실행한다. `-onlineDebugHost`를 붙인 경우에만 `DEBUG BOT`이 방을 연다. 릴리스 빌드에는 포함되지 않는다.

- **[DEBUG] 이스케이프 2인** 공개 방이 목록에 표시된다. 맵은 정상 3D 발판이 있는 기본 맵이다. 참가자가 **준비**를 눌러 방의 시작 조건이 충족되면 더미 방장이 자동으로 픽을 시작한다.
- 더미는 무작위 픽을 한 뒤 챔피언 픽에서도 자동으로 준비한다. 참가자가 픽을 확정하고 준비한 뒤 5초가 지나면 인게임을 시작한다.
- 더미는 자기 턴의 던지기를 먼저 처리한다. 그다음 움직일 수 있는 말 중 하나와 유효한 윷 결과를 무작위로 고른다. 잡기 등으로 던지기 단계에 돌아가면 다시 던진다. 액티브는 누르지 않고, 패시브와 기존 룰은 그대로 작동한다.
- 결과 화면에 도착하면 더미 입력은 끝난다. 상대가 먼저 나가거나 결과 표시 후 10초가 지나면 이전 방을 정리하고, 같은 이름의 새 공개 방을 만든다. 경기 도중 상대가 나가면 기존 경기 종료 절차를 거쳐 방을 다시 연다.

## 다시 실행

Unity의 기존 Build Settings로 Windows Development Build를 만들고, 프로젝트 루트(`unity/INDIE-GO`)에서 PowerShell로 실행한다. 아래 경로는 예시이며 빌드 위치에 맞춰 바꾼다.

```powershell
$exe = (Resolve-Path -LiteralPath './Temp/OnlineDebugHostReady/INDIE-GO-Debug.exe').Path
$dir = Split-Path -Parent $exe
$log = Join-Path $dir "dummy-$((Get-Date).ToString('yyyyMMdd-HHmmss')).log"
$bot = Start-Process -FilePath $exe -WorkingDirectory $dir -WindowStyle Hidden -PassThru -ArgumentList @(
    '-batchmode', '-nographics', '-noaudio', '-onlineDebugHost', '-logFile', ('"' + $log + '"')
)
# 생성 완료 후
Select-String -LiteralPath $log -Pattern 'Public room ready:'
# 이 명령으로 실행한 더미만 종료
# Stop-Process -InputObject $bot
```

Unity 클라이언트에서 **온라인 플레이 → 방 참가**를 열고, 목록에서 **[DEBUG] 이스케이프 2인**을 선택한다.

## 변경점

- 더미 전용 설정, 실행 인자, 자동 시작·픽·이동·재생성은 모두 `OnlineDebugHost.cs`에 있다. 이 스크립트만 제거하고 다시 빌드하면 더미 기능이 사라진다.
- 일반 온라인 코드는 타이틀에서 뷰를 얻고, 방을 생성·시작하고, 이전 접속을 닫는 공용 기능만 제공한다. 더미 클래스에 의존하지 않는다.

## 검증

Unity 6000.3.18f1 개발 빌드 더미와 별도 Unity 클라이언트로 공개 목록 참가 → 기본 3D 발판 → 15라운드 경기 종료 → 클라이언트 결과 화면 유지 → 같은 더미 프로세스의 새 공개 방(1/2명, 참가 가능)을 확인했다. 이전 방은 더 이상 참가할 수 없었다. 서비스 자동 검증 31/31 통과(.NET 9 타깃 옵션). 기존 Photon 연결·암호화 관련 로그는 이 변경의 대상이 아니다.
