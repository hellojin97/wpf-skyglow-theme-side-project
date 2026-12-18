---
description: "Skyglow Cursor Manager MVP 구현 작업"
---

# Tasks: Skyglow Cursor Manager MVP

- 기준 폴더는 `specs/001-cursor-manager/`로 정함
- 승인된 spec.mdㆍplan.mdㆍresearch.mdㆍdata-model.mdㆍcontracts/ui.mdㆍquickstart.md를 함께 사용함
- 헌장 IX에 따라 시나리오별 xUnit 시험과 수동 인수 시험을 포함함

## Format

- T번호는 실행 순서이며 [US1]부터 [US4]까지는 명세의 사용자 시나리오를 가리킴
- [P]는 선행 작업 완료 후 같은 묶음에서 서로 다른 파일을 병렬로 작업할 수 있음을 뜻함
- 각 시나리오는 먼저 실패하는 시험을 확인하고 구현 후 같은 시험과 이전 단계 시험을 다시 실행함

## Path Conventions

- 파일 경로는 저장소 루트 기준이며 아직 없는 파일은 해당 작업에서 생성함
- data-model.md의 필드 표기는 해당 문서의 개체명과 속성명을 점으로 연결함
- 시험 결과는 저장소 상대 경로로 표시하고 개인 경로ㆍ커서 사본ㆍ레지스트리 원문을 기록하지 않음

## Phase 1: Setup — 개발 환경

- [X] T001 `Skyglow.slnx`에서 Windows 11에서 .NET 10 SDK 사용 가능 여부를 확인하고 솔루션과 WPF 앱 `src/Skyglow.CursorManager/Skyglow.CursorManager.csproj`을 net10.0-windows로 생성함
- [X] T002 `tests/Skyglow.CursorManager.Tests/Skyglow.CursorManager.Tests.csproj`에서 xUnit 프로젝트에 앱 참조를 추가하고 솔루션에 포함해 Release 빌드를 확인함
- [X] T003 [P] `assets/cursors/manifest.json`에서 제공된 Skyglow-Project-Handoff.zip의 assets/cursors에서 승인된 18개 파일만 가져오고 출처ㆍ역할ㆍSHA-256ㆍ애니메이션 간격을 기록함
- [X] T004 [P] `.gitignore`에서 빌드 출력ㆍ사용자 설정ㆍ로컬 시험 결과를 제외하고 원본과 명세가 추적되는지 확인함
- [X] T005 `.github/workflows/ci.yml`에서 Windows 실행기에서 .NET 10 복원ㆍRelease 빌드ㆍ실제 설정을 쓰지 않는 xUnit 시험을 구성함
- [X] T006 `src/Skyglow.CursorManager/Skyglow.CursorManager.csproj`에서 원본과 목록을 출력 폴더에 포함하고 `src/Skyglow.CursorManager/app.manifest`에 일반 권한 실행과 PerMonitorV2를 지정함

원본 누락ㆍ해시 불일치 시 임의 대체 없이 해당 검증을 중단함

## Phase 2: Foundational — 공통 기반

- [X] T007 [P] `tests/Skyglow.CursorManager.Tests/ModelTests.cs`에서 값 없음ㆍ빈 값ㆍ읽기 실패ㆍ역할 누락ㆍ중복ㆍ출처 구분 시험을 작성함
- [X] T008 [P] `tests/Skyglow.CursorManager.Tests/IsolationTests.cs`에서 시험 저장소의 사용자별 격리와 실제 설정 접근 차단을 검증하는 시험을 작성함
- [X] T009 `src/Skyglow.CursorManager/Cursors/RoleBinding.cs`에서 역할 매핑과 값 표현을 구현함(data-model.md — RoleBinding.역할 키ㆍRoleBinding.값 존재 여부ㆍRoleBinding.값 종류ㆍRoleBinding.확장 전 원문ㆍRoleBinding.확인한 파일 내용의 SHA-256)
- [X] T010 `src/Skyglow.CursorManager/Cursors/Scheme.cs`에서 구성표와 조회 상태를 구현함(data-model.md — Scheme.출처ㆍScheme.표시 이름ㆍScheme.역할별 참조ㆍScheme.조회 결과)
- [X] T011 `src/Skyglow.CursorManager/Windows/ICursorSettings.cs`에서 현재 설정 읽기ㆍ등록ㆍ역할별 변경ㆍ다시 읽기의 경계를 분리하고 시험용 `tests/Skyglow.CursorManager.Tests/Fakes/FakeCursorSettings.cs`에 항목별 실패와 외부 변경 주입을 지원함
- [X] T012 `src/Skyglow.CursorManager/Storage/UserStore.cs`에서 현재 사용자 폴더와 시험용 임시 폴더를 분리하고 계정ㆍ경로 이탈ㆍ연결 경로를 검사함(data-model.md — 설치 원본.버전ㆍ개인 사본.내용 해시ㆍ개인 사본.확장자)
- [X] T013 `src/Skyglow.CursorManager/App.xaml.cs`에서 화면과 저장소를 연결하고 시험 대역과 실제 설정을 분리해 실제 쓰기는 잠금 상태로 시작함

공통 시험 통과와 실제 쓰기 차단을 확인한 후 시나리오 구현을 시작함

## Phase 3: User Story 1 — 현재 커서 확인과 두 구성표 비교 (P1)

**목표** Windows 설정 변경 없이 등록 목록과 현재 커서를 구분하고 두 후보를 비교함

**독립 시험** 미등록 환경에서 34개 역할 조합을 확인하고 앱 시작 전후 설정 차이가 0건인지 대조함(FR-001~006ㆍSC-001~002)

### 시험

- [X] T014 [P] [US1] `tests/Skyglow.CursorManager.Tests/BrowseContractTests.cs`에서 contracts/ui.md 기본 화면에 따라 선택ㆍ등록ㆍ활성ㆍ사용자 지정ㆍ빈 목록ㆍ부분 조회 실패ㆍ재시도 표시를 검증함
- [X] T015 [P] [US1] `tests/Skyglow.CursorManager.Tests/PreviewTests.cs`에서 34개 조합의 파일 해시ㆍ역할 설정과 배율별 렌더링 결과를 원본 기준과 자동 대조하고 손상ㆍ프레임 순서와 간격ㆍ동작 줄이기ㆍ빠른 선택 전환을 시험함

### 구현

- [X] T016 [P] [US1] `src/Skyglow.CursorManager/Windows/CursorReader.cs`에서 기본 및 사용자 목록과 활성 이름ㆍ역할별 값을 읽고 환경 변수 확장 전 원문을 보존해 일치 여부를 판정함
- [X] T017 [P] [US1] `src/Skyglow.CursorManager/Cursors/PreviewRenderer.cs`에서 원본 검증 후 LoadImageW와 DrawIconEx로 배율별 프레임을 그리고 경과 시간에 맞춰 재생하며 정지ㆍ해제 시 자원을 반환함
- [X] T018 [US1] `src/Skyglow.CursorManager/ViewModels/BrowseViewModel.cs`에서 조회ㆍ재시도ㆍ선택 취소ㆍ늦은 응답 폐기와 애니메이션 3종의 자동 및 수동 재생 상태를 연결함
- [X] T019 [US1] `src/Skyglow.CursorManager/Views/MainWindow.xaml`에서 앱 시작 창을 연결하고 현재 상태ㆍ등록 목록ㆍ후보 비교ㆍ역할별 미리보기ㆍ재생 및 정지 명령을 제공함
- [X] T020 [US1] `tests/Skyglow.CursorManager.Tests/ReadOnlyFlowTests.cs`에서 시험 대역으로 시작부터 종료까지 변경 호출 0건을 검증하고 quickstart.md의 읽기 전용 시험으로 원본 표시를 확인함

## Phase 4: User Story 2 — 선택한 구성표 등록 (P1)

**목표** 변경 승인과 실패 복구를 갖춘 등록 절차를 구현함

**독립 시험** 미등록 계정 대역으로 한 후보만 추가하고 기존 항목과 활성 상태가 유지되는지 확인함(FR-007~008ㆍFR-010~014ㆍSC-003)

### 시험

- [X] T021 [P] [US2] `tests/Skyglow.CursorManager.Tests/RegisterContractTests.cs`에서 등록 확인 창의 대상ㆍ영향ㆍ취소ㆍ기본 초점과 동일 등록ㆍ다른 경로ㆍ이름 충돌 안내를 검증함
- [X] T022 [P] [US2] `tests/Skyglow.CursorManager.Tests/JournalTests.cs`에서 세대 교체 중단ㆍ잘못된 형식ㆍ손상ㆍ권한 부족ㆍ상이한 계정ㆍ동시 요청의 쓰기 차단을 시험함
- [X] T023 [P] [US2] `tests/Skyglow.CursorManager.Tests/RegistrationFailureTests.cs`에서 복사 실패ㆍ선행 백업 실패ㆍ등록 직전 외부 변경ㆍ부분 실패ㆍ롤백 실패를 주입하고 원래 상태와 남은 항목을 대조함

### 구현

- [X] T024 [US2] `src/Skyglow.CursorManager/Storage/OperationJournal.cs`에서 세대와 실행 상태를 모델링함(data-model.md — 상태 기록.형식 버전ㆍ상태 기록.세대ㆍ상태 기록.최초 IDㆍ상태 기록.직전 IDㆍ상태 기록.진행 중 작업)
- [X] T025 [US2] `src/Skyglow.CursorManager/Operations/PendingOperation.cs`에서 항목별 쓰기 전후 기록을 구현함(data-model.md — 진행 중 작업.작업 IDㆍ진행 중 작업.종류ㆍ진행 중 작업.승인한 차이ㆍ진행 중 작업.변경 전 IDㆍ진행 중 작업.예상 결과ㆍ진행 중 작업.항목별 진행 상태)
- [X] T026 [US2] `src/Skyglow.CursorManager/Storage/JournalStore.cs`에서 같은 폴더에서 임시 기록 쓰기ㆍ디스크 반영ㆍ재검증ㆍ최초 이동ㆍ교체와 이전 세대 보존을 구현함
- [X] T027 [US2] `src/Skyglow.CursorManager/Operations/ChangeCoordinator.cs`에서 계정별 단일 작업ㆍ승인 재검사ㆍ선행 백업ㆍ결과 확인을 구현하고 역순 롤백 직전 값을 대조해 외부 변경과 확인 불가 항목을 보존ㆍ보고함
- [X] T028 [US2] `src/Skyglow.CursorManager/Storage/RegistrationBackup.cs`에서 등록 전 상태와 새 파일의 복구 범위를 구현함(data-model.md — 등록 백업.대상 구성표 값의 존재 여부ㆍ등록 백업.종류ㆍ등록 백업.원문ㆍ등록 백업.이번에 추가할 파일 목록)
- [X] T029 [US2] `src/Skyglow.CursorManager/Operations/RegisterScheme.cs`에서 이름과 17개 내용으로 중복ㆍ충돌을 판정하고 버전별 원본 복사와 등록만 수행하며 활성 설정 다시 읽기를 호출하지 않음
- [X] T030 [US2] `src/Skyglow.CursorManager/Views/ConfirmChange.xaml`에서 대상ㆍ차이ㆍ사본 생성 및 정리ㆍ복구 범위를 표시하고 취소 기본 초점ㆍEscㆍ진행 중 종료 보류를 구현함
- [X] T031 [US2] `src/Skyglow.CursorManager/ViewModels/RegisterViewModel.cs`에서 등록 명령과 확인 창을 `src/Skyglow.CursorManager/Views/MainWindow.xaml`에 연결하고 대역에서 성공 후 목록만 갱신되는지 확인함
- [X] T032 [US2] `specs/001-cursor-manager/quickstart.md`에서 별도 승인된 격리 계정에서 Windows 자체 저장 형식ㆍ17개 순서ㆍ출처 값ㆍ경로 구분과 원상복구 결과를 대조하고 차이가 있으면 실제 쓰기를 차단함

## Phase 5: User Story 3 — 적용과 실패 시 자동 복구 (P1)

**목표** 선택한 등록 항목만 적용하고 중단되거나 일부만 변경된 상태에서 복구함

**독립 시험** 두 후보가 등록된 대역을 준비하고 각 역할 변경 전후의 실패와 재시작을 재현함(FR-009~015ㆍFR-019~021ㆍSC-005~006)

### 시험

- [X] T033 [P] [US3] `tests/Skyglow.CursorManager.Tests/ApplyContractTests.cs`에서 미등록 차단ㆍ적용 직전 불일치ㆍ중복 요청ㆍ권한 거절ㆍ취소ㆍ복구 실패 안내와 재시도 명령을 검증함
- [X] T034 [P] [US3] `tests/Skyglow.CursorManager.Tests/RecoveryTests.cs`에서 단계별 중단ㆍ보류ㆍ복구 실패를 주입하고 외부 수정 보존과 첫 적용 중단 후 현재 유지ㆍ재시작 시 최초 ID 보존과 직전 ID 미생성을 검증함
- [X] T035 [P] [US3] `tests/Skyglow.CursorManager.Tests/SnapshotTests.cs`에서 개인 파일 누락ㆍ복사 도중 변경ㆍ손상된 사본ㆍ세대 교체 실패ㆍ두 복원 ID의 전환 조건을 검증함

### 구현

- [X] T036 [US3] `src/Skyglow.CursorManager/Storage/Snapshot.cs`에서 활성 상태를 표현함(data-model.md — 스냅샷.고유 IDㆍ스냅샷.기록 시각(UTC)ㆍ스냅샷.활성 이름ㆍ스냅샷.역할별 값ㆍ스냅샷.사본 참조)
- [X] T037 [US3] `src/Skyglow.CursorManager/Storage/SnapshotStore.cs`에서 현재 계정 전용 개인 사본의 복사 전후 해시와 복원 가능성을 확인하고 실패 시 변경을 차단함
- [X] T038 [US3] `src/Skyglow.CursorManager/Operations/CheckpointPolicy.cs`에서 data-model.md의 상태 기록.최초 IDㆍ상태 기록.직전 ID를 완료 상태와 함께 확정하고 첫 적용 중단 후 현재 유지 시 진행 중 작업.변경 전 ID를 최초로 보존함
- [X] T039 [US3] `src/Skyglow.CursorManager/Operations/ApplyScheme.cs`에서 승인 직후 등록과 파일을 재검사하고 활성 이름과 역할을 변경한 뒤 다시 읽기 성공과 전체 결과 일치를 검증함
- [X] T040 [US3] `src/Skyglow.CursorManager/Operations/RecoveryService.cs`에서 재실행 시 세대별 기록과 첫 적용 전 백업을 보호하고 현재 유지 확정ㆍ보류ㆍ현재 상태 백업 후 대상만 복구하는 절차를 구현함
- [X] T041 [US3] `src/Skyglow.CursorManager/Views/RecoveryView.xaml`에서 작업 전후 차이ㆍ미복구 항목ㆍ재시도ㆍ새 변경 잠금 상태를 표시하고 조회와 미리보기를 유지함
- [X] T042 [US3] `src/Skyglow.CursorManager/ViewModels/ApplyViewModel.cs`에서 적용과 복구 명령을 `src/Skyglow.CursorManager/Views/MainWindow.xaml` 및 `src/Skyglow.CursorManager/App.xaml.cs`에 연결해 대역에서 승인부터 재실행까지 검증함

## Phase 6: User Story 4 — 최초 또는 직전 설정으로 복원 (P1)

**목표** 두 복원 시점을 재실행 후에도 선택할 수 있게 하고 필요한 사본을 보호함

**독립 시험** 동일한 사용자 지정 → Classic → Blue Pulse 기록을 두 벌 준비해 최초와 직전을 별도로 복원하고 등록 목록도 대조함(FR-015~019ㆍSC-004)

### 시험

- [X] T043 [P] [US4] `tests/Skyglow.CursorManager.Tests/RestoreContractTests.cs`에서 기록 없음ㆍ최초만 존재ㆍ두 시점 동일ㆍ현지 시각ㆍ역할 차이ㆍ사본 사용 예고ㆍ손상 안내ㆍ취소를 검증함
- [X] T044 [P] [US4] `tests/Skyglow.CursorManager.Tests/RestoreFlowTests.cs`에서 첫 적용 중단 후 최초 복원ㆍ개인 원본 삭제ㆍ수정ㆍ빈 값ㆍ값 없음ㆍ등록 목록 보존ㆍ복원 후 직전 전환ㆍ복원 부분 실패를 시험함
- [X] T045 [P] [US4] `tests/Skyglow.CursorManager.Tests/CopyRetentionTests.cs`에서 공유ㆍ참조 불명 사본 보존과 정리 실패 후 다음 승인 작업 성공 시 미사용 사본만 재시도하는지 검증함

### 구현

- [X] T046 [US4] `src/Skyglow.CursorManager/Operations/RestoreSettings.cs`에서 대상 시점의 값 종류와 지정 여부를 복원하고 원본이 다르면 검증된 사본으로 연결한 뒤 결과와 직전 ID를 확인함
- [X] T047 [US4] `src/Skyglow.CursorManager/Storage/CopyCleanup.cs`에서 설정 성공과 정리 실패를 구분해 알리고 다음 승인 작업 성공 후 승인 범위에서 참조를 다시 확인해 미사용 사본 정리를 재시도하고 공통 `src/Skyglow.CursorManager/Operations/ChangeCoordinator.cs`에 연결함
- [X] T048 [US4] `src/Skyglow.CursorManager/ViewModels/RestoreViewModel.cs`에서 기록이 있는 후보와 현재 설정의 차이 및 사본 상태를 계산하고 공통 확인 창과 복원ㆍ정리 명령을 연결함
- [X] T049 [US4] `src/Skyglow.CursorManager/Views/RestoreView.xaml`에서 복원 선택 화면을 `src/Skyglow.CursorManager/Views/MainWindow.xaml`에 연결하고 재시작 후 두 후보의 독립 시험을 완료함

## Phase 7: Polish & Cross-Cutting Concerns — 실제 연동과 인수 검증

대역 시험과 Windows 저장 형식 확인을 통과하기 전에는 실제 쓰기 경로를 열지 않음

- [ ] T050 `src/Skyglow.CursorManager/Windows/SchemeRegistration.cs`에서 사용자 항목 하나만 등록하고 실패 시 이번 작업만 정리하도록 구현한 뒤 `src/Skyglow.CursorManager/App.xaml.cs`에 등록만 연결하고 적용ㆍ복원은 잠금 상태로 유지함
- [ ] T051 `specs/001-cursor-manager/quickstart.md`에서 승인된 격리 계정에서 적용ㆍ복원 잠금과 각 후보 단독 등록ㆍ기존 항목 및 활성 커서 보존ㆍ등록 실패 복구ㆍ원복을 확인함(SC-003)
- [ ] T052 `src/Skyglow.CursorManager/Windows/ActiveCursorSettings.cs`에서 T051 통과 후 활성 값 쓰기ㆍSPI_SETCURSORS 호출ㆍ17개 재조회ㆍ외부 변경을 보호하는 롤백과 다시 읽기를 구현함
- [ ] T053 `src/Skyglow.CursorManager/App.xaml.cs`에서 기존 등록 경로에 적용ㆍ복원 어댑터를 추가 연결하고 시작 시 미완료 감지와 종료 시 자원 해제를 확인함
- [ ] T054 `specs/001-cursor-manager/quickstart.md`에서 승인된 격리 환경에서 34개 조합의 설정을 자동 대조하고 Windows 실제 동작을 역할별로 수동 확인하며 취소ㆍ사본 복원ㆍ종료 후 유지ㆍ원복 결과를 기록함(SC-001~006)
- [ ] T055 [P] `src/Skyglow.CursorManager/Views/Accessibility.xaml`에서 밝은 화면과 어두운 화면의 대비ㆍ초점ㆍ선택 표시ㆍ동작 줄이기 스타일을 정의함
- [ ] T056 [P] `tests/Skyglow.CursorManager.Tests/AccessibilityTests.cs`에서 키보드 순서ㆍ초점 복귀ㆍ화면 읽기 이름ㆍ배율 이동ㆍ자동 재생 금지의 회귀 시험을 작성함
- [ ] T057 `src/Skyglow.CursorManager/Views/MainWindow.xaml`에서 공통 스타일과 스크롤ㆍ방향키ㆍ화면 읽기 안내를 전체 화면에 연결하고 배율 이동 후 위치와 초점을 검증함(FR-022~024)
- [ ] T058 `specs/001-cursor-manager/quickstart.md`에서 승인된 환경에서 두 화면 모드와 100%ㆍ150% 배율 간 이동으로 네 흐름을 키보드로 완료하고 3종 수동 재생ㆍ정지를 확인함(SC-009~010)
- [ ] T059 `specs/001-cursor-manager/quickstart.md`에서 Release에서 예열 후 목록과 미리보기를 각각 30회 측정하고 29번째 값이 2초ㆍ200ms 이내인지 환경과 함께 기록함(SC-011)
- [ ] T060 `specs/001-cursor-manager/quickstart.md`에서 승인된 사용성 시험에서 처음 쓰는 5명 중 4명 이상의 3분 내 완료와 개념 설명 성공 여부를 각각 기록함(SC-007~008)
- [ ] T061 `Skyglow.slnx`에서 다른 위치에서 복원ㆍ빌드ㆍ전체 시험을 반복하고 `specs/001-cursor-manager/quickstart.md`에 FR-001~024ㆍSC-001~011별 결과와 미검증 항목을 구분함

## Dependencies & Execution Order

### Phase Dependencies

```mermaid
flowchart TD
    A[1 환경 준비] --> B[2 공통 기반]
    B --> C[3 조회와 비교]
    C --> D[4 등록과 공통 변경 절차]
    D --> E[5 적용과 중단 복구]
    E --> F[6 최초와 직전 복원]
    D --> G[Windows 저장 형식 확인]
    G --> H[T050 등록만 연결]
    F --> H
    H --> H1[T051 등록 및 원복 검증]
    H1 --> I[T052~T053 적용과 복원 연결]
    I --> I1[T054 실제 적용과 복원 검증]
    I1 --> J[접근성과 성능 및 인수 판정]
```

### User Story Dependencies

- US1은 공통 기반만 있으면 단독 검증 가능함
- US2는 US1의 목록과 원본 판정을 재사용하고 T032의 호환성 확인은 실제 쓰기 전까지 별도로 진행 가능함
- US3는 T031까지의 공통 변경 절차와 미리 등록한 시험 데이터를 사용함
- US4는 US3의 스냅샷과 복구 절차에 의존하며 시험용 기록으로 독립 검증함
- T050은 T032와 T049까지의 대역 시험 통과가 필수임
- T032 추가 시험에서 절대 경로도 확장 문자열(REG_EXPAND_SZ)로 저장됨을 확인하고 등록 대역과 재조회 시험으로 형식 차이를 해소함
- T051의 등록 및 원복 결과를 확인한 후 T052부터 진행함

### Within Each User Story

- 시험 작성 → 실패 원인 확인 → 구현 → 독립 시험과 누적 회귀 시험 → 결과 검토 순서로 진행함
- 실제 계정의 변경은 작업 목록 승인과 별도로 변경 범위에 대한 명시적 사용자 승인을 받음
- 승인 대기 중에는 대역 시험과 읽기 전용 검증만 진행하고 미확인 작업은 체크하지 않음

### Parallel Opportunities

- T002 후 T003과 T004를 분리하고 T006 후 T007과 T008을 분리함
- T054 후 T055와 T056을 병렬 수행하고 T057에서 통합함

## Parallel Examples

- US1은 T013 후 T014와 T015를 병렬 작성하고 두 시험 확인 후 T016과 T017을 분리함
- US2는 T020 후 T021ㆍT022ㆍT023을 화면ㆍ기록ㆍ실패 시험으로 분리함
- US3는 T031 후 T033ㆍT034ㆍT035를 적용ㆍ중단ㆍ백업 시험으로 분리함
- US4는 T042 후 T043ㆍT044ㆍT045를 복원 화면ㆍ복원 결과ㆍ사본 정리 시험으로 분리함

## Implementation Strategy

- 첫 시연 범위는 T001~T020의 읽기 전용 조회와 비교로 정함
- 승인된 MVP는 P1 네 시나리오와 7단계 검증을 모두 포함함
- 등록ㆍ적용ㆍ복원은 시험 대역에서 순서대로 완성한 후 Windows에 연결함
- 단계별 산출물을 검토하고 요구사항 불일치와 미검증 항목이 남으면 완료로 판정하지 않음

## Notes

- 구현 중 설계와 Windows 동작이 다르면 차이와 대안을 기록하고 변경 범위를 합의함
- 실제 시험 결과는 quickstart.md의 판정 기준과 구분해 기록함
