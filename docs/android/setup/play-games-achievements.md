# PickDoll Play 게임즈 수집 업적

게임 프로젝트 `363534134272` 및 패키지 `com.precipi.pickdoll`의 업적 10개 등록표입니다. 기존 10·20·50개 항목은 같은 서비스 ID에서 한국어 이름·설명·아이콘과 기존 진행을 유지하고 영어 번역만 추가합니다. 신규 PNG는 앱과 Console에서 공유합니다. 기존 세 PNG 링크는 기존 앱 아이콘과 같은 디자인의 512×512 원본입니다.

| 안정 키 | 구성 필드 | 한국어 (ko-KR) 이름 / 설명 | 영어 (en-US) 이름 / 설명 | PNG | Play 게임즈 ID |
| --- | --- | --- | --- | --- | --- |
| `10` | `achievement10` | 첫 수집가 / 인형을 누적 10개 획득하세요. | First Collector / Collect 10 plushies in total. | [achievement-10.png](../media/week-17/achievements/achievement-10.png) | CgkIgNjKosoKEAIQAQ |
| `20` | `achievement20` | 꾸준한 수집가 / 인형을 누적 20개 획득하세요. | Steady Collector / Collect 20 plushies in total. | [achievement-20.png](../media/week-17/achievements/achievement-20.png) | CgkIgNjKosoKEAIQAg |
| `50` | `achievement50` | 인형 수집가 / 인형을 누적 50개 획득하세요. | Plush Collector / Collect 50 plushies in total. | [achievement-50.png](../media/week-17/achievements/achievement-50.png) | CgkIgNjKosoKEAIQAw |
| `100` | `achievement100` | 인형 100개 수집 / 인형을 누적 100개 획득하세요. | Collect 100 plushies / Collect 100 plushies in total. | [achievement-100.png](../../../Unity/Assets/PickDoll/Resources/CollectionBadges/achievement-100.png) | CgkIgNjKosoKEAIQBw |
| `200` | `achievement200` | 인형 200개 수집 / 인형을 누적 200개 획득하세요. | Collect 200 plushies / Collect 200 plushies in total. | [achievement-200.png](../../../Unity/Assets/PickDoll/Resources/CollectionBadges/achievement-200.png) | CgkIgNjKosoKEAIQCw |
| `500` | `achievement500` | 인형 500개 수집 / 인형을 누적 500개 획득하세요. | Collect 500 plushies / Collect 500 plushies in total. | [achievement-500.png](../../../Unity/Assets/PickDoll/Resources/CollectionBadges/achievement-500.png) | CgkIgNjKosoKEAIQCA |
| `1000` | `achievement1000` | 인형 1000개 수집 / 인형을 누적 1000개 획득하세요. | Collect 1000 plushies / Collect 1000 plushies in total. | [achievement-1000.png](../../../Unity/Assets/PickDoll/Resources/CollectionBadges/achievement-1000.png) | CgkIgNjKosoKEAIQCg |
| `species-3` | `achievementSpecies3` | 서로 다른 인형 3종 / 서로 다른 인형을 3종 획득하세요. | Collect 3 different plushies / Collect 3 different plush species. | [achievement-species-3.png](../../../Unity/Assets/PickDoll/Resources/CollectionBadges/achievement-species-3.png) | CgkIgNjKosoKEAIQCQ |
| `species-6` | `achievementSpecies6` | 서로 다른 인형 6종 / 서로 다른 인형을 6종 획득하세요. | Collect 6 different plushies / Collect 6 different plush species. | [achievement-species-6.png](../../../Unity/Assets/PickDoll/Resources/CollectionBadges/achievement-species-6.png) | CgkIgNjKosoKEAIQBg |
| `species-12` | `achievementSpecies12` | 서로 다른 인형 12종 / 서로 다른 인형을 12종 획득하세요. | Collect 12 different plushies / Collect 12 different plush species. | [achievement-species-12.png](../../../Unity/Assets/PickDoll/Resources/CollectionBadges/achievement-species-12.png) | CgkIgNjKosoKEAIQBQ |

## 신규 7개 일괄 등록

Google [업적 일괄 가져오기 형식](https://developer.android.com/games/pgs/integrate-achievements)을 사용합니다. 아래 매핑은 PGS 게임의 기본 언어가 한국어인 경우이며, 가져오기 전 게임 세부정보에 영어(미국)를 추가합니다. 기본 언어가 영어라면 메타데이터의 이름과 설명에 영어를 쓰고 그 이름을 두 매핑의 공통 키로 사용합니다. 한국어 번역을 가져올 때는 게임에 구성된 한국어 로캘 코드를 확인합니다. [PGS 도움말의 지원 언어 표](https://support.google.com/googleplay/android-developer/table/4419860)는 한국어를 `ko`로 표기합니다. 표의 `ko-KR`은 한국어 콘텐츠 구분입니다.

| 파일 | 신규 7개 행의 필드 순서와 값 |
| --- | --- |
| `AchievementsMetadata.csv` | 한국어 이름, 한국어 설명, `False`, 빈 단계 수, `Revealed`, `5`, 목록 순서 `4`부터 `10` |
| `AchievementsLocalizations.csv` | 메타데이터의 한국어 이름, 영어 이름, 영어 설명, `en-US` |
| `AchievementsIconsMappings.csv` | 메타데이터의 한국어 이름, 링크된 PNG의 파일명 |
| 이미지 7개 | 신규 PNG 7개를 CSV와 같은 ZIP 루트에 포함 |

CSV는 헤더 없이 UTF-8로 작성합니다. 새 업적은 앱이 로컬 영수증으로 달성을 계산한 시점에 완료를 보고하는 표준 업적입니다. 신규 점수는 항목당 5점으로 제안합니다. 기존 항목은 일괄 생성 ZIP에 포함하지 않고 각 항목의 영어 탭을 편집합니다.

## 발급 ID 연결

신규 발급 ID 7개를 위 안정 키에 따라 `Unity/Assets/PickDoll/Resources/GameServicesConfiguration.asset`에 연결했습니다. 기존 세 ID와 App ID는 유지합니다. 빈 신규 필드와 중복 신규 ID는 전송 대상에서 제외됩니다. 미연결 항목도 로컬 배지로 표시되며, 기존 인증과 업적 전송은 계속됩니다. 계정 선택과 현재 인증 소유자 확인은 기존 전송 조건을 따릅니다.

배지 원본 재생성은 `python Unity/tools/Create-AchievementIcons17.py --expanded`를 사용합니다. Editor 검증은 기존 프로젝트 캐시에서 `-batchmode -nographics -executeMethod PickDoll.Checks.WeekSeventeenServiceChecks.RunExpandedAchievementReview --pickdoll-week17-check`를 실행합니다. UI는 기기 언어가 영어일 때 업적 화면만 영어를 사용하고 나머지 언어는 한국어를 사용합니다.

## 업적 목록 조회 진단

내부 진단 전용 Android 빌드의 일반 실행에 문자열 인수 `--es pickdoll.achievementListDiagnostic compare`를 앱 시작 Intent에 추가합니다. 승인된 시험 환경에서 새 프로세스로 시작하고 Unity 로그의 `PICKDOLL_ACHIEVEMENT_LIST_DIAGNOSTIC` 행을 확인합니다. 일반 로그인과 계정 도감 선택을 완료해야 하며, 대상의 일반 자동 전송이 끝난 뒤 프로세스당 최대 한 쌍을 실행합니다.

대상은 누적 10개, 고유 3종, 고유 6종입니다. 같은 인증 세대에서 SDK `load(false)` 다음 `load(true)`를 한 번만 호출합니다. 로그는 공개 업적 키별 누락/잠김/해금 관측과 응답의 stale 여부, 수치 Task 코드 및 경과를 기록합니다. 조회 실패는 미확인으로, 소유자 변경이나 시간 초과는 폐기로 기록합니다. 진단은 SDK 목록 캐시를 갱신할 수 있습니다. 진단 코드에서 별도 업적 전송이나 저장 조작은 호출하지 않습니다. 기존 게임의 서비스 동작은 평소와 같습니다. 표준 Release 및 기존 Play code28에는 활성화 경로가 없습니다. 진단용 Gradle 내보내기는 RC1과 같은 입력으로 `-executeMethod PickDoll.Editor.WeekTwentyFourRelease.ExportAchievementDiagnosticGradle`을 실행합니다. 성공 마커는 `PICKDOLL_RC1_ACHIEVEMENT_DIAGNOSTIC_EXPORT_READY`입니다. 진단용과 표준 내보내기 모두 Release 옵션을 사용하며, 진단용에만 빌드 단위 define을 전달합니다. 표준 `ExportGradle`은 IL2CPP 메타데이터에서 진입 인수와 로그가 빠졌는지 확인합니다. 실제 내부 트랙 검증에는 Play App Signing으로 배포된 진단 빌드와 별도 승인이 필요합니다.
