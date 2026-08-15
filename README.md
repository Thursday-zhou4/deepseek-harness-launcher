# DeepSeek Harness Launcher

Windows 下 DeepSeek Harness（[`@deepseek-ai/dsh`](https://www.npmjs.com/package/@deepseek-ai/dsh) Web 版）的桌面启动器：一个单文件、免安装的托盘应用。双击即用，把 Harness 藏进系统托盘，像微信一样常驻右下角。

> 非官方社区工具，与 DeepSeek 官方无关联。仅支持 Windows 10/11。

## 功能

- **单文件**：一个约 400 KB 的 `DeepSeekHarness.exe`，双击即用；首次运行自动安装到 `%LOCALAPPDATA%\DeepSeek Harness\` 并创建桌面快捷方式（黑鲸鱼图标）
- **现代化启动卡片**：白色圆角进度窗（DeepSeek 蓝进度条、可拖动），就绪后自动打开页面
- **完全静默**：不弹任何终端 / PowerShell / 控制台窗口；启动时无系统通知
- **系统托盘**：
  - 左键：唤起已有的 Harness 窗口（不重复开标签）；没有窗口时自动启动已安装的 Chrome 应用，兜底新开标签
  - 右键：微信式菜单（光标右上方），只有一个「退出」
  - 点击托盘外任意位置菜单自动关闭（全局鼠标钩子保障）
- **退出即关闭一切**：点「退出」会结束 DSH 服务进程树并关闭所有 Harness 浏览器窗口
- **单实例**：重复双击只会唤起页面，不会重复启动
- 多显示器 / 高 DPI 适配，操作日志记录在 `%USERPROFILE%\.dsh\launcher.log`

## 使用

1. 从 [Releases](../../releases) 下载 `DeepSeekHarness.exe`
2. 双击运行（放哪里都行，首次运行会自动完成安装 + 创建快捷方式）
3. 之后都用桌面上的「DeepSeek Harness」快捷方式启动

### 前置要求

- **Windows 10/11**（64 位）
- **Node.js LTS**（含 npx）——Harness 本体通过 `npx @deepseek-ai/dsh web` 按需下载。未安装时会弹出提示引导到 nodejs.org
- 首次启动服务需要联网（下载依赖）

## 托盘操作

| 操作 | 效果 |
|---|---|
| 左键图标 | 唤起 Harness 页面 |
| 右键图标 | 弹出菜单（右上方） |
| 菜单 → 退出 | 关闭 DSH 服务 + 关闭 Harness 窗口 + 退出托盘 |

## 从源码构建

无需 Visual Studio，用 Windows 自带的 .NET Framework 编译器即可：

```bat
build.cmd
```

产物为 `DeepSeekHarness.exe`（图标与启动图在编译时内嵌）。

依赖文件说明：

- `dsh-tray.cs` —— 全部源码（C# / WinForms，.NET Framework 4.8）
- `assets/dsh-whale.svg` —— 鲸鱼 logo 源图（取自 Harness GUI favicon）
- `assets/dsh-whale.ico` —— 托盘/快捷方式图标（PNG 打包多尺寸）
- `assets/preview.png` —— 启动窗高清渲染图
- `assets/dsh-app.ico` —— exe 应用图标（经典 BMP 格式，供 csc `/win32icon`）
- `assets/gen-app-ico.js` / `make-ico.js` —— 图标生成脚本（需 Node + sharp）

## 常见问题

- **双击后提示需要 Node.js**：安装 Node.js LTS（勾选加入 PATH）后重试
- **进度条走满 120 秒提示超时**：多为网络原因（下载依赖失败），日志见 `%USERPROFILE%\.dsh\dsh-web.log`
- **托盘图标不在右下角**：在任务栏「^」溢出区把它拖出来
- **杀毒软件误报**：无签名的小工具可能被启发式误报，添加信任即可；源码全公开可自行审查与构建

## License

[MIT](LICENSE)
