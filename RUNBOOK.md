# Aurora 工作区

Windows 与 Mac 是独立版本，文件夹平级：

- [win/RUNBOOK.md](win/RUNBOOK.md)：原 Windows WPF项目，源码/脚本/构建/启动都移入 win/。
- [mac/RUNBOOK.md](mac/RUNBOOK.md)：独立 Mac 客户端、Mac 网关、检查与双架构打包。

Git 根目录为当前目录。两版本不互相引用源码或运行数据。Windows 启动入口为 `win/启动Aurora.cmd`，Mac 应用包为 `mac/artifacts/Aurora-mac-arm64.zip` 或 `Aurora-mac-x64.zip`。
