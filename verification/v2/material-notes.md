# 第二版素材核验

所有 PNG 来自同一个本地 UTdrSpriteLibrary 原版包，经 CLI `--original` 导出，运行时仅使用项目中的副本。完整元数据、变体 ID 和 SHA-256 在 `assets/sprites/*/metadata.json` 与 `assets/provenance.json`。

- `spr_ralsei_down_playwithears`：13 帧、29×40、原点 `(4,-3)`，所有帧的世界脚底为 43。原图本身存在倾身和抬腿，保持一个固定原点，不按每帧可见轮廓重新居中。当前提供的 GML 中未查到该第五章名称的直接动作时长，第二版的每帧 5/6/12 ticks 为独立桌宠预览参数。
- `spr_ralsei_wave_start`：3 帧、26×40、原点 `(0,-3)`。第二章 `gml_Object_obj_dw_leave_Step_0.gml` 第 48–52 行使用 `image_speed=0.2`，15 ticks 后切换 `spr_ralsei_wave_down`，对应三帧各 5 ticks。
- `spr_ralsei_wave_down`：4 帧、26×39、原点 `(-2,-4)`。第五章 `gml_Object_obj_credits_ch5_castle_area_1_Step_0.gml` 第 30–31 行有 0.2 的播放速度。第二版选择两轮，再逆序使用抬手帧收尾；收尾与轮数是桌宠编排。
- `spr_ralsei_book_look`：选择第四章 16 帧变体 `1c516b36f764eecc377f3f3d556b782354241496aa7938ed0c3bdf494e239119`。实际前 0–2 帧为侧身看书架，后 3–15 帧是摆弄耳朵。第四章 `gml_Object_obj_dw_church_bookshelfpuzzle_Step_0.gml` 第 530 行起用于书架场景。第二版只使用前三帧，与原版书堆组成长待机场景；不将其标成拿书、翻页动画。
- `spr_dw_castle_ralsei_books`：原版书堆、23×25、原点 `(0,0)`。放在场景 `(36,20)`，不覆盖角色，所有非透明像素与原 PNG 完全一致。

画布由 32×48 扩展为 64×48，向角色右侧提供道具空间；角色原点仍为 `(6,2)`，地面仍为 y=45。预览位于 `composed-contact.png`，其中绿色水平线是检查用参考线，不出现在桌宠窗口。

原 Mini 项目没有写入或修改。第一版吹风四帧与每帧 8/30 秒保持不变。
