# 插件市场实现

## 站点入口

在账号菜单打开「插件市场」。授权依据是当前站点的管理员身份。选择「添加 GitHub 源」并预览后，先从作者的独立可信渠道核对公钥指纹。确认订阅会保存仓库数值 ID、目录和公钥指纹。刷新不会改变已安装版本；更换仓库或公钥会被拒绝。

Server/RoundTableMeeting/Market 提供站点服务。GET /api/market 读取本地快照，管理员通过同一路径下的 preview、subscribe、refresh、remove 管理来源，stage、uninstall、cancel、apply 管理安装计划。写入操作使用 JSON POST，要求同源和当前管理员授权。stage 锁定选中的版本、平台、指纹与摘要。撤销和立即应用带上计划的唯一票据，旧页面不能操作后续新计划。

## 安装、升级和排障

安装包由站点从源仓库的 Releases 下载。暂存、摘要和签名校验在加载代码前完成。管理员可以选择立即应用，也可以等待运维按原有部署方式重启站点。服务启动时先完成核心数据库初始化，再恢复市场文件事务，最后扫描已生效的扩展。

同一站点的 extensions 与 market 是服务程序旁的相邻目录。更新站点本体时应在停机后一起保留这两个目录、站点数据库和聊天数据。不要把运行目录当作可分发的插件成品。市场文件不放在网站静态资源目录下。

- market/state.json 保存站点订阅、来源归属、待执行计划和公开条目。整份快照先写临时文件再替换。
- market/packages 存放批准的 ZIP，market/transactions 保存尚未提交的文件事务。进程中止后，已记录成功的事务补做归档，其余事务还原原目录。
- market/backups 保存升级前的代码和数据，market/failed 保留未能完成初始化的候选目录，market/uninstalled 保留卸载前的目录。重新安装时核对原来源与密钥，不将业务数据交给别的发布者。
- 每个市场插件由站点启动独立工作进程，使用与站点相同的系统账号。管理员仍需信任作者。进程隔离可降低插件异常退出对站点的影响，不能限制同一系统账号本身的文件访问权。

发生失败时先查看「已安装」中的状态和服务端日志。若正在等待的房间或事件使卸载无法进行，先由房主切换场景、处理未完成的业务并检查消息交接。恢复文件事务失败时保留原始目录，核实权限与磁盘状况再重启，不要单独删除业务数据库。

## 社区运营

管理员从插件市场选择版本公开到本站社区。填写推荐理由后该条目优先展示，留空则普通展示。调整推荐理由或公开新版本时需重新确认。下架后游客无法再读取该条目。下架不会卸载插件。取消订阅同时移除该源的公开条目。

市场的 publish 和 unpublish 只改变本站社区，无需向 GitHub 写入。游客可以直接访问 `/community`，页面通过 `GET /api/community` 获取公开快照。登录用户通过 `POST /api/community/review` 提交推荐意见和评论，重新提交会更新本人评价。撤回使用 `POST /api/community/withdraw`。服务端从当前会话识别评价人。读取与评价均不触发对外下载。

## 作者发布与验签

独立插件作者可按[插件开发者工具](../014-插件开发者工具/impl.md)安装本地 npm 包，创建工程并在测试房间验证，使用随包 CLI 完成本地签名和验包。下面的仓库命令适用于持有圆桌源码的作者。两者共用脚手架、目录协议和市场校验器。

作者在自己的电脑上构建、签名并决定何时发布。站点管理员添加公开仓库，核实发布者指纹后选择安装版本。订阅或刷新只读取目录，不会运行构建脚本或自动安装。房主从站点可用场景中选择插件。普通成员不能替站点订阅仓库或安装插件。

### 从空工程生成两个平台的安装包

以下命令在圆桌仓库根目录用 PowerShell 7 执行。准备 Node.js 24 和 .NET 10 SDK。示例把独立工程和发布成品分别放在两个目录。签名私钥放在 Git 仓库之外，避免进入源码、安装包和发布物。

```powershell
$key = Join-Path $HOME '.roundtable-author/table-scenes.pem'
$project = '.local/hello-scene'
$output = '.local/hello-release'
node sdk/market/cli.mjs keygen $key
node sdk/market/cli.mjs init $project --id hello --name '问候'
foreach ($platform in 'win-x64', 'linux-x64') {
    node "$project/build.mjs" $platform
    node sdk/market/cli.mjs pack "$project/dist/$platform" --platform $platform --output $output --key $key --market-name '我的场景' --description '向当前房间成员打招呼'
}
node sdk/market/cli.mjs verify $output --id hello
```

- `keygen` 首次生成 ECDSA P-256 私钥并输出公钥指纹。私钥使用 PKCS#8 PEM 格式，未加密。请限制文件访问权限、离线备份并通过管理员能独立核实的渠道传递指纹。一个仓库所有平台、插件和版本共用同一把密钥。重复执行不会覆盖现有密钥。
- `init` 要求目标目录不存在。生成的工程带本地场景 SDK 包和客户端类型声明，可以离开圆桌仓库单独编译。修改 `client/index.js` 和 `server/StarterScene.cs` 实现界面与服务端动作，维护 `extension.json` 的名称、版本、标签和双端入口。示例界面通过 `greet` 动作读取当前成员的问候语。
- `pack` 只接受干净的构建成品，根目录包含 `extension.json`、`client/` 和 `server/`。不要使用运行中的插件目录。工具拒绝链接、根目录多余文件、数据库和私钥等敏感内容，仍需作者审查实际打包的静态资源和依赖。`--platform` 填目标运行标识，`--output` 指定发布目录，`--key` 指向本地私钥。`--market-name`、`--description`、`--release` 分别指定目录名、插件简介和同仓库发行标签。示例默认发行标签为 `hello-v0.1.0`。
- `verify` 会校验整个目录的签名，并逐一核对指定插件的本地附件摘要、压缩包结构、入口、清单和 SDK。成功后目录中有 `hello-0.1.0-win-x64.zip`、`hello-0.1.0-linux-x64.zip` 和 `roundtable-market.json`。验包不会启动插件。
- 再次发布前先把默认分支最新的 `roundtable-market.json` 放入新的发布目录。打包保留其他插件。同版本可追加平台，同一平台的已发布成品不能替换。发布新版本时提升 `extension.json` 的三段正式版本号，重新打包全部目标平台。新版本只包含本次打包的平台，工具拒绝版本回退。

### 官方扩展和公开发布

官方构建复用相同的签名与校验工具。在仓库根目录使用 PowerShell 7.3 以上、项目对应的前端依赖工具及官方作者持有的私钥。下例构建五子棋，默认生成 Windows 和 Linux 的 x64 安装包。脚本按需复制仓库根目录市场清单作为合并起点，不修改默认分支。

```powershell
$officialKey = Join-Path $HOME '.roundtable-author/official.pem'
./sdk/market/build-official.ps1 -Id gomoku -Key $officialKey -Output .local/official-release -Description '邀请伙伴对弈'
node sdk/market/cli.mjs verify .local/official-release --id gomoku
```

只有准备对外发布时才执行 `publish`。作者使用已登录且对目标仓库有发布权限的 GitHub CLI，将下方示例仓库替换为自己的公开仓库。命令先做本地验签，再创建 GitHub Release，上传指定插件各平台 ZIP。不存在的标签由 GitHub 从默认分支创建，发布前请确认默认分支指向预期源码。

```powershell
node sdk/market/cli.mjs publish .local/hello-release --id hello --repo octo-lab/table-scenes
```

附件发布成功后，作者审阅目录差异，按仓库协作流程将 `roundtable-market.json` 更新到默认分支根目录。发布命令不会代为提交或推送该文件。之后可本地执行 `node sdk/market/cli.mjs verify-github octo-lab/table-scenes --id hello`。圆桌仓库中还可在默认分支手动运行「校验圆桌场景插件发行包」工作流，填写该仓库已发布的插件标识。GitHub Actions 仅以只读权限检查当前仓库默认分支目录和同仓库 Release 附件。流程不接触作者私钥，无需设置签名 Secret，也不签名、上传附件或创建 Release。

### 目录和签名协议

管理员在市场输入 `https://github.com/octo-lab/table-scenes` 或 `octo-lab/table-scenes`。若默认分支为 `main`，作者可以通过 `https://raw.githubusercontent.com/octo-lab/table-scenes/refs/heads/main/roundtable-market.json` 查看目录原文。站点通过 [GitHub 仓库接口](https://docs.github.com/en/rest/repos/repos#get-a-repository) 取得固定仓库 ID，通过 [内容接口](https://docs.github.com/en/rest/repos/contents#get-repository-content) 读取默认分支的原始 JSON。附件由仓库、发行标签和文件名共同确定，目录不能指定其他下载地址。

下面截取本地签名示例的 Windows 包。附件摘要、公钥和签名仅用于说明格式，实际发布以作者工具生成的值为准。

```json
{
  "name": "圆桌官方插件",
  "description": "",
  "plugins": [
    {
      "id": "gomoku",
      "name": "五子棋",
      "description": "房主切换到五子棋，邀请成员入座对弈或观战。",
      "version": "0.0.1",
      "tags": ["棋类"],
      "sdkVersion": "0.1.0",
      "release": "gomoku-v0.0.1",
      "packages": [
        {
          "platform": "win-x64",
          "asset": "gomoku-0.0.1-win-x64.zip",
          "sha256": "01f249fa0c0a9ab68ca09021fec2374dc0e2c2d3eeeb94446378ffa8f4002190",
          "publicKey": "MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEqR8TVWjMQD8F+Cu+zwA7Wy1FWV4redtLbiDlRmPmkfAu9bnaVpcVmoqAHuIMBPfvFTC8rDRQtZbHO2fuSZizDQ==",
          "signature": "nQTluJNJ/S0zWNw+ukcew7ZIO5eLhTbH14hrWqNuARK9Ls+cdNzTuHzogWnBK4oUejneCUOu1URMQycle7Qwcw=="
        }
      ]
    }
  ]
}
```

每个安装包单独签名。`publicKey` 是 DER 编码的 SPKI 公钥再做标准 Base64 编码。指纹为原始 DER 字节的 SHA-256，以小写十六进制展示。`sha256` 为 ZIP 文件原始字节的 SHA-256，同样使用小写十六进制。

签名输入使用 UTF-8。每个字符串前写入 4 字节大端字节数，再写入正文，不加分隔符。字段顺序固定如下。

1. 字符串 `RoundTableMeeting.market.package.v1`。
2. 插件的 `id`、`name`、`description`、`version`、`sdkVersion`、`release`。省略简介时使用空字符串。
3. 用 4 字节大端整数写入标签数量，按原顺序逐个写入标签字符串。省略标签时数量为零。
4. 安装包的 `platform`、`asset`、小写 `sha256` 和完整的 `publicKey` 字符串。

对以上字节计算 SHA-256，以 ECDSA P-256 签名。`signature` 为 64 字节 IEEE P1363 签名的标准 Base64，前后各 32 字节分别为大端整数 `r` 和 `s`。站点拒绝空目录、未签名包、签名不符和同仓库混用密钥。首次订阅时管理员独立核实发布者指纹，之后刷新检查仓库身份和指纹。仓库名称或版本变化不能绕过绑定。验签能证明签名者认可这份产物，具体代码是否值得运行仍由管理员判断。
