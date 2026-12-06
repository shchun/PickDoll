# 18주차 저장·이전 설계

## 기존 저장과 이전

17주차까지의 `collection-v1.json`과 `collection-v1.json.bak`은 읽기 전용 원본으로 남긴다. 첫 실행 때 primary를 우선 읽고, primary가 없거나 유효하지 않을 때 backup을 읽는다. 기존 버전 1 형식, 티켓 중복 여부, 종류 ID를 모두 검증한 뒤 별도 `collection-v2.json`에 guest bucket을 원자적으로 기록한다. 두 원본 파일은 이름 변경·삭제·덮어쓰기를 하지 않는다. 새 파일 쓰기가 실패하면 앱은 v1을 계속 보존하고 저장 오류를 표시하며, 잘못된 데이터는 빈 저장으로 초기화하지 않는다. 재실행 때 v2가 유효하면 migration을 반복하지 않는다.

## 새 수집 원장과 소유권

v2는 owner별 영수증 ID 집합을 저장한다. guest는 `guest` bucket, Play Games 계정은 현재 세션의 Player ID를 SHA-256으로 변환한 로컬 키 bucket을 사용한다. 원본 Player ID는 저장·로그·클라우드 payload에 쓰지 않는다. 클라우드 snapshot은 현재 계정의 영수증과 schema만 담는다. 계정별 local bucket과 계정별 Saved Games slot을 사용하므로 계정 A의 로컬 기록을 계정 B에 자동 전송하지 않는다.

로그인 자체는 guest 연결 동의로 보지 않는다. 인증이 취소/무효화되면 새 획득은 guest bucket에 기록하고 이전 계정 bucket은 유지한다. guest 영수증이 있고 새 계정에 연결할 때는 guest와 계정 로컬 기록 수를 보여주고, 사용자가 `guest를 계정에 합치기` 또는 `계정 저장 사용, guest 유지`를 고른다. 선택 뒤에만 해당 계정 slot을 열어 SDK가 반환한 snapshot 수, 고유 ID 합집합 결과, 계정 최종 수를 표시한다. 서비스/cache source는 구분할 수 없으므로 snapshot 수를 서버 수로 단정하지 않는다. 연결을 선택하면 ID별 합집합을 해당 계정 bucket에 저장하고 같은 ID 재연결은 no-op 처리한다. 계정 저장만 선택하면 guest bucket은 그대로 둔다. 연결 중 오류가 나도 원본 guest와 v1은 보존한다.

## 충돌 해결

영수증 ID가 같은 두 기록의 종류가 같으면 한 건으로 병합한다. ID는 같지만 종류가 다르면 손상 또는 발급 충돌로 보고 해당 로컬 병합/업로드를 중단한다. local 원본·backup은 덮어쓰지 않는다. Snapshot의 정상 충돌은 SDK manual conflict callback에 전달된 두 payload만으로 같은 합집합을 계산한다. 이때 현재 기기의 local 데이터가 callback에 있다고 가정하지 않는다. 잘못된 schema·중복 ID·크기 초과 payload는 병합하지 않는다. SDK는 충돌마다 resolver 호출을 요구한다. 해석할 수 없는 두 payload는 SHA와 함께 기기 로컬 recovery archive에 보존한 뒤 SDK가 요구하는 canonical metadata를 선택하고 동기화를 실패 처리한다. 이 archive는 클라우드 백업이 아니며 로컬 진행과 함께 보존한다. 화면은 충돌 미해결 상태와 진행/복구 사본 보존을 요약한다. 명시적 재시도 확인은 현재 계정의 현재 archive 집합 fingerprint에만 적용하고 사본은 삭제하지 않는다. 재시도는 새 cloud read·검증·owner 확인을 다시 수행하며 새 충돌이 생기면 새 확인을 요구한다. 복구 사본을 저장하지 못해 `.blocked` 상태인 경우는 확인만으로 우회하지 않고 지원 검토가 필요하다.

## 저장 순서와 오프라인

인형 획득은 active local bucket에 원자적으로 commit한 뒤 UI count를 갱신한다. 클라우드 업로드는 별도 비동기 단계이며 실패해도 local 수집을 되돌리지 않는다. 로그인/네트워크가 가능해지면 local과 cloud를 ID 집합으로 합쳐 cloud에 commit하고, 받은 cloud 집합도 local account bucket에 원자 저장한다. 중간 종료 후에는 같은 ID 집합을 다시 처리하므로 재시도해도 증가분이 중복되지 않는다. 클라우드 commit 완료는 SDK가 성공 callback을 보냈다는 의미로 표시하고, 실제 서버 왕복 검증은 허가된 합성 slot에서 별도 확인될 때까지 완료로 간주하지 않는다.

## 허가된 합성 slot 관찰 방법

SDK `ReadNetworkOnly`도 캐시로 fallback할 수 있고 callback에는 source provenance가 없다. 따라서 읽기 성공만으로 서버 데이터를 읽었다고 주장하지 않는다. 별도 배정 후 A 환경에서만 새 전용 slot에 slot GUID와 분리된 예측 불가 challenge를 담은 합성 영수증을 쓴다. 앱 캐시가 독립된 B 환경에는 slot만 전달하고 실제 반환 bytes를 별도 파일과 SHA-256으로 출력한다. 호스트가 A/B 결과의 schema·ticket·종류를 직접 대조하며, B에 기대 payload나 challenge를 주입하지 않는다. 빈 slot이면 실패로 기록하고 쓰지 않는다. 이는 서비스 매개 전달 확인이며 서버 내구성이나 두 기기 동시 동기화 증거가 아니다.

A 인수는 `--pickdoll-week18-savedgames-probe=write|pickdoll_week18_test_<slot-guid>`, B 인수는 `--pickdoll-week18-savedgames-probe=read|pickdoll_week18_test_<slot-guid>`이며 Editor/Development 빌드에서만 허용한다. challenge는 A가 내부에서 생성해 payload와 A 보고서에만 남긴다. 각 실행의 collection, diagnostics, probe report, payload, claim은 새 GUID의 OS 임시 root 하위에 두고 canonical 경계를 검사한다. 잘못된 인수는 실제 인증·SDK 호출보다 먼저 거부한다. B의 읽기는 `CommitUpdate`를 호출하지 않지만 SDK open이나 conflict resolver가 서버 상태를 바꿀 가능성이 있어 완전한 server read-only 보장은 아니다. 예상 밖 conflict/빈 slot은 실패로 처리한다. 정확 SHA, 독립 캐시 환경, 동일 테스트 계정, 실제 slot 이름, 쓰기/읽기 단계, 보존 기간을 감독이 배정하기 전에는 호출하지 않는다. 사용자 데이터·기존 캐시 삭제/초기화, 계정 전환, 권한 확대는 금지한다.

## 범위와 미검증

이번 주는 단일 기기 저장 형식·migration·저장 어댑터·실패/중단 회복 및 허가된 전용 합성 slot 왕복에 집중한다. 두 기기 동시 오프라인, 재설치·전체 계정 전환 시나리오는 19주차에 둔다. Play Console 설정/동의, 실제 사용자 계정·기록 변경, Unity/빌드/기기 검증은 별도 자원·사용자 조작 배정 전 수행하지 않는다.

번들 SDK 버전 표기는 `package.json` 2.3.0, editor marker 2.2.1, `PluginVersion.VersionString` 2.1.0으로 서로 다르다. 소스에는 사용할 Saved Games API가 있으나 실제 package/runtime 버전·Android compile 호환은 Unity 검증 전까지 미확인으로 기록한다.
