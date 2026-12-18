# Implementation Plan: Skyglow Cursor Manager MVP

**Branch** `main` | **Date** 2026-12-18 | **Spec** `specs/001-cursor-manager/spec.md`

**Input** 승인된 명세와 2026-12-18 결정 4건을 기준으로 함

## Summary

- 독립 실행형 설정 창에서 현재 커서와 두 구성표를 비교함
- 등록ㆍ적용ㆍ복원은 같은 승인 및 복구 절차를 사용하되 변경 대상을 분리함
- 대역 시험과 Windows 형식 대조 후 등록만 연결하고 격리 계정에서 등록과 원복을 확인한 뒤 적용ㆍ복원을 연결함

```mermaid
flowchart TD
    V[설정 창] --> M[화면 상태와 명령]
    M --> P[원본 검사 및 미리보기]
    M --> C[변경 조정 및 복구]
    C --> W[Windows 설정 읽기와 쓰기]
    C --> B[계정별 백업과 작업 기록]
    C --> P
```

## Technical Context

- **Language/Version** C#ㆍ.NET 10 LTSㆍ`net10.0-windows`
- **Primary Dependencies** WPFㆍMVVMㆍWin32 P/Invokeㆍ기본 제공 JSON 및 파일 처리 기능을 사용함
- **Storage** 현재 계정의 로컬 앱 데이터 아래 `Skyglow/CursorManager`에 설정ㆍ기록ㆍ사본을 분리함
- **Testing** xUnit 자동 시험과 Windows 11 수동 인수 시험을 구분함
- **Target Platform** Windows 11 일반 사용자 환경에서 모니터별 DPI 인식(PerMonitorV2)을 사용함
- **Project Type** 서비스나 상주 프로세스가 없는 데스크톱 앱으로 구성함
- **Performance Goals** 프로세스 시작부터 목록 조작까지 2초ㆍ선택부터 첫 프레임까지 200ms를 각각 95백분위 통과 상한으로 정함(SC-011)
- **Constraints** 네트워크 없이 동작하고 관리자 권한 상승ㆍ시스템 파일 교체ㆍ승인 없는 쓰기를 금지함
- **Scale/Scope** 현재 계정의 기존 목록 전체와 Skyglow 2종ㆍ17개 역할ㆍ원본 18개ㆍ복원 시점 2개를 다룸

## Constitution Check

| 헌장 | 설계 전 확인 | 설계 후 판정 근거 |
|---|---|---|
| IㆍIIㆍX | Windows 보호와 일반 권한 | 통과 — 현재 계정만 변경하고 종료 시 핸들과 입력 자원을 해제함 |
| IIIㆍIV | 명시적 승인과 복원 | 통과 — 변경 전 사본 검증ㆍ작업 기록ㆍ부분 복구를 설계함 |
| VㆍVI | 독립 실행과 접근성 | 통과 — 단독 실행ㆍ키보드ㆍ배율 이동ㆍ동작 줄이기를 화면 계약에 포함함 |
| VIIㆍVIII | 단순성 및 실측 | 통과 — 앱과 시험 프로젝트만 두고 측정 조건과 판정법을 지정함 |
| IXㆍXIIIㆍXIV | 명세 일치 및 호환성 | 통과 — 요구사항별 시험과 기존 구성표ㆍ이전 백업 보호 조건을 지정함 |
| XIㆍXII | 경로 독립성 | 통과 — 저장소 상대 경로와 실행 시 확인한 사용자 폴더를 구분함 |

- 설계 전 차단 사유와 설계 후 예외가 없음
- 위 판정은 설계 검토 결과이며 Windows 동작과 성능은 구현 후 검증함

## Project Structure

### Documentation (this feature)

```text
specs/001-cursor-manager/
├── spec.md
├── checklists/requirements.md
├── plan.md
├── research.md
├── data-model.md
├── contracts/ui.md
└── quickstart.md
```

### Source Code (repository root)

```text
Skyglow.slnx
assets/cursors/
src/Skyglow.CursorManager/
├── Views/
├── ViewModels/
├── Cursors/
├── Operations/
├── Windows/
└── Storage/
tests/Skyglow.CursorManager.Tests/
.github/workflows/ci.yml
```

**Structure Decision** 구현 예정 구조이며 이번 단계에서는 설계 문서만 작성함

- 화면은 선택ㆍ진행ㆍ오류 상태를 표시하고 변경 판단은 Operations에서 수행함
- Windows 접근과 저장소만 시험용 대역으로 교체할 수 있게 분리함
- 파일 검사와 미리보기 준비는 화면 입력을 막지 않게 수행하고 이전 선택의 늦은 결과를 버림

### 구현 순서와 통과 조건

1. 원본 18개의 출처ㆍ해시를 고정하고 두 구성표의 미리보기와 읽기 전용 조회를 검증함(FR-001~006)
2. 등록과 활성 설정이 분리되는지 대역으로 확인하고 Windows 자체 저장 형식을 승인된 격리 환경에서 대조함(FR-007~009)
3. 변경 전 백업ㆍ중단 복구ㆍ두 시점 전환을 대역으로 먼저 검증함(FR-010~021)
4. 등록부터 실제 쓰기를 단계적으로 연결하고 각 단계에서 원상복구를 확인한 뒤 적용ㆍ복원으로 확대함
5. 네 시나리오의 키보드ㆍ배율ㆍ동작 줄이기와 성능ㆍ사용성 시험을 완료함(FR-022~024ㆍSC-001~011)

## Complexity Tracking

- 원칙 예외 없음
- 작업 기록은 여러 설정과 파일을 변경하는 도중 앱이 종료돼도 복구하기 위해 유지함
- 후속 모듈ㆍ외부 서비스ㆍ별도 데이터베이스는 도입하지 않음
