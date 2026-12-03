# PickDoll 업적 아이콘

| 확정 조건 | Console 업로드 PNG | SVG 원본 | 구분 |
| --- | --- | --- | --- |
| 누적 10개 | `achievement-10.png` | `achievement-10.svg` | 브론즈·별 1개 |
| 누적 20개 | `achievement-20.png` | `achievement-20.svg` | 핑크·별 2개 |
| 누적 50개 | `achievement-50.png` | `achievement-50.svg` | 골드·별 3개 |

PNG는 각각 512×512 RGBA이며 바깥 배경은 투명하다. 로컬라이즈 문구·숫자·폰트를 넣지 않았고, 원형 표시에서도 주요 도형이 잘리지 않도록 배치했다. `preview.png`의 숫자는 비교용이며 업로드 아이콘에는 없다. 잠금 상태 회색 이미지는 별도로 만들지 않았다.

기존 프로젝트의 자체 제작 토끼·핑크·크림 색과 `Unity/tools/Create-Branding14.py`의 원본 도형을 사용했다. 외부 이미지·사진·유료 에셋을 포함하지 않으며, 프로젝트 내 기존 브랜딩과 같은 사용 범위의 신규 파생 자산이다. SVG 원본과 PNG 내보내기는 `Unity/tools/Create-AchievementIcons17.py`로 재생성한다.

규격 근거: [Google 공식 업적 통합·아이콘 지침](https://developer.android.com/games/pgs/integrate-achievements#icon_guidelines). Console 업로드·공개·출시는 수행하지 않았다. 설정 절차는 감독 저장소의 기존 `play-console-setup.html`을 따른다.
