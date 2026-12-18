# HURRY UP!

바탕화면에 상주하며 마감 기한을 직관적으로 추적하는 **픽셀 아트 감성 Windows 데스크톱 플래너**입니다.  
C# WPF(.NET 8)와 로컬 SQLite 기반으로 제작되었으며, 별도 설치 과정 없는 단일 실행 파일(`.exe`)로 동작합니다.

---

## 주요 기능

- **실시간 카운트다운 & 진행률 바**
  - UTC Unix 타임스탬프 기반으로 100% → 0% 남은 시간을 정밀하게 계산합니다.
  - 마감 기한을 수정해도 기존 진행률이 깨지지 않고 동적으로 재계산됩니다.
- **포스트잇 윙 (Post-it Wing)**
  - 마감이 임박한 상위 일정을 노트 옆구리에 포스트잇 형태로 띄워줍니다.
  - 창을 모니터 가장자리로 옮기면 남은 공간을 DPI 보정으로 계산해 좌·우로 자연스럽게 반전되며, 완료/삭제/실패 시 탈착 및 재배치 애니메이션이 재생됩니다.
- **완료 · 실패 · 재도전 & 메달 시스템**
  - 마감 시간이 지나면 실시간(또는 오프라인 재실행 시) 자동 실패 처리 후 알림을 표시합니다.
  - 실패한 일정은 재도전할 수 있으며, 성공 회차(1회차/2회차/3회차+)에 따라 **금·은·동 메달**이 집계됩니다.
  - 페이지네이션과 연도/월별 필터링을 지원합니다.
- **데스크톱 상주 위젯 UX**
  - **7색 파스텔 픽셀 테마** 실시간 전환 및 `둥근모꼴` 픽셀 폰트 내장
  - **투명도 조절 슬라이더**, **항상 위 고정(`Topmost`)**, **위치 잠금**
  - **클릭 통과(유령) 모드**: 항상 위 고정 상태에서 활성화 가능하며, 다른 프로그램 단축키와 충돌하지 않도록 **시스템 트레이 아이콘 더블클릭**으로 즉시 해제됩니다.
  - **시스템 트레이 상주** 및 **Windows 부팅 시 자동 실행** 지원

<p align="center">
  <img src="https://github.com/user-attachments/assets/3a0462e2-2a2d-41a7-a597-ff81aded7b6f" width="500" alt="HURRY UP! 실행 화면" />
</p>

---

## 기술 스택

- **Framework:** C# / .NET 8 WPF (`net8.0-windows`)
- **Architecture:** MVVM (`CommunityToolkit.Mvvm`)
- **Database:** SQLite (`Microsoft.Data.Sqlite`) + `Dapper`
- **OS Integration:** Win32 API (`WS_EX_LAYERED`, `WS_EX_TRANSPARENT`, `WS_EX_TOOLWINDOW`, 다중 모니터 DPI 보정)

---

## 다운로드 및 실행

1. 우측 **[Releases](../../releases)** 페이지에서 최신 버전의 `HurryUp.exe`를 다운로드합니다.
2. 원하는 폴더에 옮긴 뒤 실행합니다. (.NET 런타임 및 폰트가 내장되어 있어 별도 설치가 필요 없습니다.)
3. 최초 실행 시 Windows SmartScreen 경고가 표시되면 `추가 정보` → `실행`을 선택합니다.

> **로컬 데이터 저장 경로:** `%APPDATA%\HurryUp` (`hurryup.db`, `settings.json`)

---

<details>
<summary>직접 빌드하기</summary>

```powershell
git clone [https://github.com/Cheon039/HurryUp.git](https://github.com/Cheon039/HurryUp.git)
cd HurryUp/HurryUp
dotnet publish -c Release -r win-x64 --self-contained true -o ./publish
