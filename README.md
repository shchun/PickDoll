# PickDoll

Unity로 만드는 Android 3D 인형뽑기 게임입니다. 물리 집게로 7종의 인형을 뽑고 도감을 채우며, 획득 기록은 기기에 저장합니다.

[문서 사이트 (GitHub Pages)](https://shchun.github.io/PickDoll/) · [다운로드·베타 릴리즈](https://github.com/shchun/PickDoll/releases) · [제작 일정](https://shchun.github.io/PickDoll/android/plans/android-project-plan.html#schedule)

## 플레이

- Android: 릴리즈의 APK를 설치합니다. 기존 앱이 있다면 덮어쓰기 설치합니다.
- Windows: 릴리즈의 ZIP 전체를 풀고 `Start-PickDoll.cmd`를 실행합니다.
- 조이스틱으로 이동하고 GRAB으로 집습니다. 화면 드래그로 시점을 바꾸고 핀치·휠로 확대합니다. COLLECTION은 도감, SETTINGS는 음량·진동 설정입니다.

현재 베타 단계이며, 클라우드 복원은 아직 지원하지 않습니다. 앱 데이터 삭제나 기기 변경에 주의하세요.

## 개발

Unity 6.5 (`6000.5.5f1`) 프로젝트는 `Unity/`, 현재 씬은 `Assets/PickDoll/Scenes/Week15.unity`입니다.

[Unity 실행·빌드 안내](Unity/README.md) · [15주차 결과](https://shchun.github.io/PickDoll/android/reports/android-week-15-results.html)

초기 MuJoCo 프로토타입은 [pickdoll.py](pickdoll.py)와 [제작 기록](https://shchun.github.io/PickDoll/mujoco/reports/week-3-results.html)에 남겨두었습니다.
