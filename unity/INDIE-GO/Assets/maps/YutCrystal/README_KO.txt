수정동굴맵    |    Unity 6000.3.27f1 · Built-in · 고정 16:9

기존 UI 씬에 추가하는 순서
1. 패키지의 항목을 모두 가져옵니다. 다른 테마를 설치하지 않아도 이 패키지만으로 쓸 수 있습니다.
2. 기존 UI와 게임 카메라를 유지하고 이전 맵의 배경·지면·보드만 비활성화합니다.
3. Assets/YutCrystal/YutCrystal_All.prefab 하나를 Hierarchy 최상위에 넣습니다.
   위치와 회전은 (0, 0, 0), 스케일은 (1, 1, 1)로 둡니다.
4. 게임 스크립트가 표시되는 Inspector의 자물쇠를 잠그고 Hierarchy에서 YutCrystal_All → Board29를 펼칩니다.
   29개 자식 GameObject를 실제 게임의 이동 경로에 따라 GameObject 또는 Transform 필드에 드래그합니다.
   Project에 있는 OBJ 원본 대신 Hierarchy에 배치된 인스턴스의 자식을 연결합니다.
   맵을 전환하면 활성 맵의 자식으로 참조를 다시 연결합니다. 씬을 저장합니다.

구성
Background2D   먼 배경. Background/Far.jpg와 카메라 구도에 맞춘 평면입니다.
Map3D          Ground와 지형별 입체 오브젝트입니다. 이름별로 선택해 확인할 수 있습니다.
BoardBase      바닥에 붙는 경로 선과 접지 그림자입니다. 칸을 옮길 때는 Contact를 꺼 주세요.
Board29        각 칸은 별도 OBJ와 Transform을 사용합니다. 피벗은 말이 서는 윗면 중앙입니다.
각 부품도 독립 프리팹으로 들어 있습니다. 통합본과 함께 배치하면 중복됩니다.

칸 배치
0~5     Top_0 ~ Top_5      화면 위 왼쪽에서 오른쪽
6~13    Left_1, Right_1 … Left_4, Right_4  좌우 한 쌍씩 아래 방향
14~19   Bottom_0 ~ Bottom_5   화면 아래 왼쪽에서 오른쪽
20~27   UpperLeft, LowerLeft, UpperRight, LowerRight 순서, _1은 중앙 쪽, _2는 모서리 쪽
28      Center
번호는 Hierarchy 배열 순서입니다. 이동 로직이나 출발점은 기존 게임 설정을 사용합니다.
Shared/SlotCenters.csv에는 로컬 좌표와 카메라 뷰포트 좌표가 있습니다. 뷰포트의 원점은 왼쪽 아래입니다.
칸의 윗면 Y는 모두 0.122, 바닥 Y는 0입니다. 말의 발바닥 피벗을 칸의 Transform.position에 맞춥니다.

기준 카메라
Transform Position (0, 16.3575, 15.449343), Rotation (46.63548, 180, 0)
Perspective / Physical Camera 켬 / Sensor Size (36, 20.25) / Focal Length 40.2975
Lens Shift (0, -0.068) / Gate Fit None / Clipping Planes 0.5 ~ 50 / Default 레이어 표시
기존 카메라 설정이 같으면 변경할 필요가 없습니다. 16:9가 아닌 화면은 게임의 화면비 유지 설정을 확인하세요.

사용 범위
고정 시점에 맞춰 재질과 조명을 구웠고 가려진 뒷면·밑면과 화면 밖은 생략했습니다.
카메라를 크게 돌리거나 오브젝트 위치를 바꾸면 가려져 있던 면과 배경이 비어 보일 수 있습니다.
표현은 정적입니다. 플레이어 UI, 게임 진행 코드, 말, 카메라, 씬, 충돌체는 포함하지 않습니다.
