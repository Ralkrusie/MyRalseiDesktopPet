# 更新日志

## v1.3.1（Windows）

下载 [Ralsei-DesktopPet-Windows.zip](https://github.com/Ralkrusie/MyRalseiDesktopPet/releases/download/v1.3.1/Ralsei-DesktopPet-Windows.zip)，完整解压后双击 `Ralsei.exe`。默认按 `Ctrl+G` 开关跟随。

### 更新内容

- 新增「活动与落点 → 悬挂时置顶窗口」。停止跟随，把桌宠拖到窗口上沿松手，窗口就会保持置顶。拖走桌宠后，窗口恢复原来的置顶状态。
- 多个窗口同时置顶时，后挂的窗口排在前面。点击其他置顶窗口也能切换顺序。同一窗口挂着多只桌宠时，最后一只启用置顶的桌宠离开或关闭此项，窗口才会恢复原来的状态。
- 下载包中的新桌宠默认开启「吸附应用窗口」和「悬挂时置顶窗口」。每只桌宠都能单独调整。在「全局设置 → 外观与声音 → 伙伴」可分别设置新伙伴的默认值。
- 拖动窗口时，桌宠跟随更及时。窗沿短暂移出屏幕时，桌宠会留在原处等一下，减少闪烁。
- 挂着桌宠的置顶窗口不再挡住全局设置、自由活动和跟随鼠标的伙伴。

### 从旧版升级

退出桌宠，备份 `data` 文件夹和 `pet.config.json`。将新版解压到新文件夹，首次启动前把旧版的 `data` 文件夹复制到新版 `Ralsei.exe` 旁，保留新版配置文件。

**从 v1.3.0 恢复的桌宠会保留原来的吸附设置，新增的置顶功能默认关闭。** 想让窗口置顶，右键点击这只桌宠，在「活动与落点」里勾选「吸附应用窗口」和「悬挂时置顶窗口」。[使用手册](https://github.com/Ralkrusie/MyRalseiDesktopPet/blob/v1.3.1/docs/guide.md)

## v1.3.0（Windows）

### 下载与升级

下载 [Ralsei-DesktopPet-Windows.zip](https://github.com/Ralkrusie/MyRalseiDesktopPet/releases/download/v1.3.0/Ralsei-DesktopPet-Windows.zip)，完整解压后双击 `Ralsei.exe`。默认按 `Ctrl+G` 开关跟随。

从旧版升级时，先退出桌宠，备份 `data` 文件夹和 `pet.config.json`。将新版解压到新文件夹，首次启动前把旧版的 `data` 文件夹复制到新版 `Ralsei.exe` 旁，保留新版配置文件。[使用手册](https://github.com/Ralkrusie/MyRalseiDesktopPet/blob/v1.3.0/docs/guide.md)

### 更新内容

- 新增窗口悬挂。勾选「活动与落点 → 吸附应用窗口」，停止跟随后拖到窗口上沿松手。桌宠会随窗口移动，最小化时隐藏，恢复窗口后重新显示。
- 新增伙伴问候。同一屏幕上靠近的空闲伙伴可以互相打招呼。可手动触发，也可为每只伙伴单独开关自动问候。
- 优化伙伴管理。支持从单桌宠模式直接连续邀请、切回单桌宠、恢复上次的伙伴和编队。受邀伙伴可在右键菜单中单独送回并清除其记录。
- 新增 6 段白羊动画，五章共 68 段。第二章新增「战斗胜利」「治疗祷言」「摇篮曲（唱歌）」「捂嘴笑」，第四章新增「Nuzzle」，第五章新增「Nuzzle it」。
- 新增「场景动画 → 查找动画」。可按名称、别名、形态、章节或编号查找，直接播放或收藏，也可前往 GitHub 提议新动画。
- 新存档预设白羊、黑羊各 3 段收藏。已有存档的收藏保持不变。
- 更新随包使用说明，补充存档迁移步骤和常见问题解答。
