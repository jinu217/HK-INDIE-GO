한국맵  |  29칸 윷놀이 프리팹

기존 한국맵 업데이트
이전 한국맵과 같은 파일 경로와 GUID를 사용합니다. 직접 수정한 에셋은 먼저 백업해 두세요. 기존 씬에 YutHanok_All 프리팹이 연결되어 있다면 변경된 파일을 모두 덮어쓰면 됩니다. 두 번째 인스턴스를 추가하지 마세요. Board29의 경로와 칸의 순서 및 좌표는 동일합니다. 프리팹을 Unpack 했거나 일부 메시나 머티리얼을 별도로 교체했다면 Map3D와 Background2D의 연결을 확인하세요. 구버전 InnerHouse 개체가 남아 있으면 끄세요.

기존 UI 씬에 설치
1. 패키지 안의 모든 파일을 가져옵니다. 각 패키지는 혼자서도 작동합니다.
2. 기존 씬의 게임 카메라와 Canvas는 유지합니다. 기존 맵이 있다면 겹치는 배경, 지면, 윷판을 꺼 주세요.
3. Project에서 Assets/YutHanok/YutHanok_All.prefab 하나를 Hierarchy 최상위에 놓습니다. 위치와 회전은 (0, 0, 0), 스케일은 (1, 1, 1)입니다.
4. 게임 스크립트의 Inspector를 잠그고 Hierarchy에서 YutHanok_All → Board29를 펼칩니다. 29개 자식 오브젝트를 기존 게임의 이동 순서에 맞게 GameObject 또는 Transform 필드에 지정하고 씬을 저장합니다.
5. 칸의 Transform.position은 말이 놓이는 윗면 중앙입니다. 발바닥이 기준인 말은 그대로 놓을 수 있습니다. 새 테마를 독립된 인스턴스로 바꾸면 활성 인스턴스의 자식을 참조하세요.

부품별 사용
Background2D는 먼 배경, Map3D는 지면과 소품, BoardBase는 판의 바탕과 고정 접지 그림자, Board29는 29개의 입체 칸입니다.
_All 프리팹은 이 네 부품을 모두 포함합니다. 부품을 중복으로 넣지 마세요. 칸을 이동하거나 숨길 때에는 정적 그림자인 BoardBase/Contact를 따로 끌 수 있습니다.
Map3D 안의 Hanok3D를 펼치면 담장 PerimeterWall, 나무 대문 TimberGate, 기와지붕 GiwaRoof, 열린 문짝 OpenDoors, 등 CheongsaLanterns를 따로 선택할 수 있습니다. Map3D의 Maple은 입체 단풍 가지입니다. Background2D의 Courtyard는 평평한 안마당, 툇마루 앞 섬돌, 안채와 양쪽 행랑이 이어지는 단일 2D 배경입니다. 담장과 문, 문 밑의 얕은 문지방, 대문 앞 여유 공간은 Map3D에 있습니다. 문짝은 해당 시점에서 보이는 면으로 제작했으며 고정 상태입니다.

자식 순서와 화면 위치
Shared/SlotCenters.csv에 각 칸의 이름, 기준점의 로컬 좌표와 뷰포트 좌표가 있습니다. CSV는 Hierarchy 순서이며 게임의 이동 경로는 프로젝트마다 다릅니다.
위쪽 왼쪽부터 Top_0 ~ Top_5 (0~5), 좌우 변을 위에서부터 번갈아 Left_1, Right_1 ~ Left_4, Right_4 (6~13), 아래 왼쪽부터 Bottom_0 ~ Bottom_5 (14~19)입니다.
대각선은 UpperLeft, LowerLeft, UpperRight, LowerRight 순서입니다 (20~27). _1은 중앙 쪽, _2는 모서리 쪽입니다. 정중앙은 Center (28)입니다.

카메라와 렌더링
Unity 6000.3.27f1, 기본 렌더 파이프라인, 16:9 고정 구도에서 확인했습니다. 사용 중인 프로젝트의 카메라가 동일한 구도라면 그대로 사용합니다.
기준 카메라 Position (0, 16.3575, 15.449343), Rotation (46.63548, 180, 0), Perspective, Physical Camera 사용.
Sensor Size (36, 20.25), Focal Length 40.2975, Lens Shift (0, -0.068), Gate Fit None, Near 0.5, Far 50. Default 레이어가 보여야 합니다.
보이지 않는 면과 화면 밖은 일부 생략했으므로 자유 회전 카메라에는 맞지 않습니다. 씬, 카메라, UI, 게임 로직, 말과 충돌체는 포함하지 않습니다.
