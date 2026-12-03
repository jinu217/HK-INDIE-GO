초원 보드판 / Meadow Board Tiles
================================

기존 Royal_Board_Tiles_OBJ.zip의 크기와 배치 체계를 유지하면서,
사용자가 제공한 초원 보드 이미지를 참고해 재질과 입체 장식을 바꾼 세트입니다.
원본 이미지 자체를 평면에 붙인 모델이 아닙니다. 고사리, 잎맥, 금속 테두리는 메쉬입니다.
참고 이미지의 조명과 작은 표면 무늬까지 픽셀 단위로 복제한 것은 아닙니다.

1. 파일 구성
-------------
Tile_Normal.obj              : 일반 팔각 타일 1개
Tile_Corner.obj              : 안쪽 모서리가 잘린 고사리 타일 1개
Tile_Center.obj              : 네 방향으로 뻗은 금빛 잎 문양 중앙 타일 1개
Board_Layout_NoGuides.obj     : 일반 24 + 모서리 4 + 중앙 1 = 29개 타일
Board_Layout_WithGuides.obj   : 위 29개 타일 + 독립된 배치 가이드
Board_Placement_Guide.obj    : 번호, 외곽선, 중심점, 경로, 10 x 10 경계 가이드

각 OBJ 옆의 같은 이름 MTL과 textures 폴더도 함께 사용하세요.
OBJ만 복사하면 PNG 텍스처 및 재질을 찾지 못할 수 있습니다.

Meadow_Board_Editable.blend   : 타일 원형 3종, 29개 독립 배치, 가이드, 조명과 카메라
board_layout.json            : 기준 치수와 모든 슬롯의 좌표/회전
placement.csv                : 29개 슬롯의 좌표/회전 표
material_manifest.json       : 색상, 금속성, 거칠기, 텍스처 연결 정보
validation.json              : 실제 OBJ 재수입 및 원본 호환성 검사 결과
Unity/Editor/MeadowBoardAssembler.cs : 개별 피벗과 재질을 유지하는 프리팹 생성 도구
source/                      : 제작/렌더/검증 코드와 원본 기준 측정값
renders/                     : 이 메쉬를 실제 Blender에서 렌더링한 PNG 이미지

2. 원본과 동일한 크기 및 피벗
-----------------------------
OBJ의 Y가 위쪽입니다. 단위와 전체 배율은 기존 보드판과 동일합니다.
아래 치수는 가로 X / 높이 Y / 세로 Z 순서입니다.

일반 타일 : 1.125347 / 0.108 / 1.125347
모서리    : 1.620000 / 0.214 / 1.620000
중앙      : 2.500000 / 0.230 / 2.500000

타일 전체 배치 외곽 : 9.32 x 9.32
배치 가이드         : 10 x 10
독립 타일 바닥 중심 : (0, 0, 0)
전체 배치 타일 바닥 : Y = 0.008
기존 맵 기준 바닥   : Y = 0.004

중요: 일반 타일은 원본의 모든 버텍스 위치가 유지됩니다.
모서리/중앙은 밑판과 외곽 프레임의 위치 및 전체 폭/높이를 유지하고,
그 안의 왕실 꽃/보석 장식만 초원 문양으로 새로 모델링했습니다.
원본 29개 슬롯의 좌표, 회전값, 타입, ID를 바꾸지 않았습니다.
모서리 타일은 기존과 같이 안쪽 절단면을 향하도록 90도씩 회전합니다.
고사리 문양도 해당 타일의 일부이므로 타일과 함께 회전합니다.

3. 디자인 및 재질
-----------------
일반: 크림색 석재, 가장자리의 옅은 올리브/이끼 얼룩, 얇은 금색 테두리.
모서리: 크림색 석재 프레임, 올리브색 원형 바탕, 세 개의 말린 고사리,
        작은 밑동 잎, 원형 금속 테두리, 외곽의 금색 잎 장식.
중앙: 꿀빛 금속 바탕, 8방향의 잎, 촘촘한 잎맥, 네 방향 끝 장식.

textures/meadow_ivory_albedo.png    : 석재 원색 텍스처
textures/meadow_moss_albedo.png     : 올리브색 바탕 텍스처
textures/meadow_honeygold_albedo.png: 중앙 금속 바탕 텍스처

PNG는 조명과 그림자가 없는 Base Color 용도입니다.
렌더의 밝기와 반사는 PNG에 구워 넣지 않았습니다.
OBJ/MTL만으로 렌더 엔진의 PBR 표현이 모두 동일하게 전달되지는 않습니다.
metallic/roughness 값은 material_manifest.json 및 Blender 재질에 포함되어 있습니다.

4. Unity에 넣기
---------------
기존 왕실 보드를 덮어쓰지 않고, Assets 안의 별도 Meadow_Board_Tiles 폴더에
OBJ, MTL, textures, JSON, Unity 폴더를 함께 넣는 구성을 권장합니다.
동일한 이름의 OBJ라도 폴더를 분리하면 기존 왕실 에셋을 보관할 수 있습니다.

가장 간편한 사용:
  - Board_Layout_NoGuides.obj를 기존 보드와 같은 Transform/Scale에 배치합니다.
  - 스케일은 기존 보드와 동일하게 적용합니다. 이 파일 자체에는 크기 변경이 없습니다.
  - Board_Layout_WithGuides.obj는 편집용 가이드 확인에 사용합니다.

각 타일을 독립된 피벗으로 옮기거나 회전하려면:
  1) 동봉한 Unity/Editor/MeadowBoardAssembler.cs를 프로젝트에 넣습니다.
  2) Project 창에서 동봉 OBJ 중 하나를 선택합니다.
  3) Tools > Meadow Board > Create editable board prefabs를 실행합니다.
  4) 생성된 Generated_MeadowBoard 폴더의 프리팹을 사용합니다.

도구는 다음을 생성합니다:
  Tile_Normal.prefab / Tile_Corner.prefab / Tile_Center.prefab
  MeadowBoard_Editable.prefab                  : 피벗이 분리된 29개 타일
  MeadowBoard_Editable_WithGuides.prefab       : 위 보드 + EditorOnly 가이드
  Materials 폴더                             : 동봉 재질 정보로 생성한 재질

스크립트는 사용 중인 파이프라인을 보고 Standard, URP/Lit, HDRP/Lit을 선택합니다.
Unity Editor에서의 실제 실행/컴파일은 이 제작 환경에서 검사하지 않았습니다.
검증한 것은 Blender에서의 OBJ 재수입, 텍스처 참조, 치수 및 좌표 일치입니다.

OBJ는 피벗/인스턴스 계층을 별도 메타데이터로 저장하지 않습니다.
전체 배치 OBJ 안에는 타일이 개별 이름으로 분리되어 있지만, 가져오는 도구에 따라
그룹의 피벗이 보드 원점이 될 수 있습니다. 독립 피벗은 위 프리팹 생성 도구 또는
Tile_*.obj 3종을 placement.csv에 맞춰 배치하는 방법으로 유지하세요.

5. 프리뷰와 가이드
------------------
01_meadow_board_lit.png      : 전체 보드 조명 렌더
02_meadow_board_top.png      : 정탑뷰, 투명 배경
03_meadow_board_guides.png   : 가이드와 타일 정탑뷰
04_placement_guide.png       : 가이드만 있는 정탑뷰
05_three_tile_types.png     : 타일 3종의 입체 형태 비교
06_normal_tile.png          : 일반 타일 단독
06_corner_tile.png          : 모서리 타일 단독
06_center_tile.png          : 중앙 타일 단독

프리뷰의 초록 회색 바닥과 조명은 확인용이며 OBJ에는 포함되어 있지 않습니다.
가이드 중심점과 일부 경로는 타일 밑에 있으므로, 가이드만 있는 OBJ나 PNG에서
모든 번호와 중심점을 가장 잘 확인할 수 있습니다.
이 세트는 보드 타일 에셋입니다. 초원 환경 맵, 난간, 깃발 등은 포함하지 않습니다.

6. 재생성
----------
Blender 5.3에서 source/build_meadow_board.py를 실행하면 OBJ/MTL/BLEND가 생성됩니다.
textures 폴더와 source/original_layout_reference.json을 함께 유지하세요.
source/render_meadow_board.py로 실제 3D 렌더를 재생성할 수 있습니다.
source/verify_meadow_board.py는 기준 치수와 OBJ 재수입 결과를 검사합니다.
제작 스크립트의 GPU 설정은 이 환경의 AMD HIP 장치 기준이므로,
다른 장비에서는 Cycles 디바이스를 해당 장비 또는 CPU로 변경해야 합니다.
