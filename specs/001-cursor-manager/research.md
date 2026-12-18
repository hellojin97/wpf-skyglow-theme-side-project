# Cursor Manager 기술 조사

## 실행 환경과 시험

- **결정** 지원 중인 [.NET 10 LTS](https://dotnet.microsoft.com/en-us/platform/support/policy/dotnet-core)와 [WPF 데스크톱 SDK](https://learn.microsoft.com/en-us/dotnet/core/project-sdk/msbuild-props-desktop)를 선택함
- **근거** 헌장 기술 범위에서 Windows 전용 프로젝트와 기본 제공 기능으로 화면ㆍ저장ㆍ연동을 구성할 수 있음
- **대안** 별도 MVVM 패키지 없이 속성 변경 알림과 명령만 사용해 의존성을 줄임
- **결정** [GitHub Actions](https://docs.github.com/en/actions/tutorials/build-and-test-code/net)의 Windows 실행기에서 .NET 10 SDK를 준비하고 복원ㆍ빌드ㆍxUnit 시험을 수행함
- **근거** [시험 격리 원칙](https://learn.microsoft.com/en-us/dotnet/core/testing/unit-testing-best-practices)에 따라 메모리 대역과 임시 폴더로 실패 지점을 재현함
- **대안** 자동 시험에서는 실제 로그인 계정의 커서나 레지스트리를 변경하지 않음

## 구성표 등록과 활성 설정

- **결정** Windows 기본 목록은 `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Control Panel\Cursors\Schemes`를 읽기 전용 후보로 사용함
- 사용자 목록은 `HKCU\Control Panel\Cursors\Schemes`에서 읽고 선택한 Skyglow 이름 한 개만 추가함
- 활성 설정은 `HKCU\Control Panel\Cursors`의 구성표 이름과 역할별 값으로 구분함
- 등록 형식은 제공된 `Install-Skyglow.ps1`의 17개 경로를 쉼표로 연결하는 방식을 기준으로 함
- 쉼표가 포함되어 구분할 수 없는 경로나 불완전한 목록은 원본을 보존하고 변경을 중단함
- **근거** [Windows 테마 형식](https://learn.microsoft.com/en-us/windows/win32/controls/themesfileformat-overview)은 역할과 커서 파일의 연결을 설명함
- 위 레지스트리 위치ㆍ값 형식ㆍ순서는 Windows 11에서 확인해야 하는 호환성 가정임
- 격리 계정에서 Windows 자체 UI로 저장한 전후 값과 종류ㆍ순서ㆍ구성표 출처 값을 비교함
- 추가 값이 필요하면 승인 범위와 백업 대상에 포함하고 불일치가 남으면 실제 적용을 차단함
- 적용ㆍ복원ㆍ활성 설정 롤백 뒤 [SystemParametersInfoW](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-systemparametersinfow)의 `SPI_SETCURSORS`로 다시 읽음
- 등록만 할 때는 다시 읽기를 호출하지 않음
- 호출 성공과 17개 값ㆍ파일 내용 재조회가 모두 일치해야 적용 성공으로 판정함
- [GetCursorInfo](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-getcursorinfo)는 현재 포인터 하나만 관찰하므로 전체 화면 결과는 역할별로 별도 확인함
- **결정** 승인된 사람 선택(Person)의 정적 커서 파일과 Windows 공유 커서([IDC_PERSON](https://learn.microsoft.com/en-us/windows/win32/menurc/about-cursors))의 표시 픽셀을 다시 읽기 후 비교함
- 불일치할 때만 승인한 경로ㆍ값 종류ㆍ파일 해시를 재확인하고 [SetSystemCursor](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-setsystemcursor)로 해당 세션의 사람 선택을 보정함
- 공유 핸들을 보존하고 별도로 불러온 커서 핸들만 Windows에 전달함
- 보정 호출 실패 또는 재비교 불일치 시 기존 롤백ㆍ복구 절차를 따름
- **근거** Windows 11 빌드 26300에서 17개 값과 파일이 일치해도 다시 읽기 직후 사람 선택만 기본 모양으로 관찰됨
- **대안** 개별 커서 교체만으로 영구 설정을 관리하거나 상주 프로세스로 재적용하는 방식은 제외함

## 미리보기와 화면 배율

- **결정** 원본 해시를 확인한 뒤 [LoadImageW](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-loadimagew)로 커서를 읽고 [DrawIconEx](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-drawiconex)로 프레임을 앱 내부에 그림
- **근거** 제공된 파일 헤더에서 일반 선택(ArrowPulse)은 18프레임ㆍ간격 6/60초로 확인함
- 작업 중(AppStarting)과 사용 중(Wait)은 각각 12프레임ㆍ간격 5/60초로 확인함
- 세 파일에 별도 재생 순서와 개별 속도 표가 없어 원본별 프레임 간격을 사용함
- 경과 시간으로 프레임을 선택하고 [화면 배율](https://learn.microsoft.com/en-us/dotnet/api/system.windows.media.visualtreehelper.getdpi?view=windowsdesktop-10.0) 변경 시 32ㆍ48ㆍ64픽셀 후보 중 필요한 크기를 다시 선택함
- 선택 해제ㆍ창 종료 시 재생 예약과 소유한 커서ㆍ그리기 자원을 해제함
- **대안** GIF 대체는 실제 원본과 재생 결과가 달라질 수 있어 제외함
- 원본 기준 프레임과 배율별 렌더링 결과를 자동 대조하고 Windows 11의 실제 표시와 움직임은 역할별로 수동 확인함

## 백업과 중단 복구

- **결정** 변경 전에 현재 계정 전용 폴더에서 임시 기록을 저장하고 [Flush(true)](https://learn.microsoft.com/en-us/dotnet/api/system.io.filestream.flush?view=net-10.0) 후 다시 읽어 검증함
- 최초 생성은 같은 폴더에서 덮어쓰기 없이 이동하고 갱신은 [File.Replace](https://learn.microsoft.com/en-us/dotnet/api/system.io.file.replace?view=net-10.0)로 이전 세대를 남김
- **근거** 파일 교체만으로 여러 Windows 값과 파일 전체가 한 번에 확정되지는 않음
- 작업 기록을 먼저 남기고 개별 항목을 대조해 미완료 작업을 식별함
- **대안** 단일 백업 파일을 계속 덮어쓰면 최초와 직전 상태를 독립적으로 유지할 수 없어 제외함
