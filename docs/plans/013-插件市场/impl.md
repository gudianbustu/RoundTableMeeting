# 插件市场实现

## 站点入口

在账号菜单打开「插件市场」。授权依据是当前站点的管理员身份。在「插件源」中直接预览官方源 https://github.com/gudianbustu/RoundTableMeeting.Extensions，或选择「添加 GitHub 源」预览其他仓库。若仓库身份已确认但默认分支根目录的 roundtable-market.json 返回 404，提示尚未提供可用目录。网络故障和仓库查询失败分别按实际错误提示。核实数值仓库 ID 后确认订阅，刷新不改变已安装版本。

Server/RoundTableMeeting/Market 提供站点服务。GET /api/market 读取本地快照，管理员通过同一路径下的 preview、subscribe、refresh、remove 管理来源，stage、replace、uninstall、cancel、apply 管理安装计划。写入操作使用 JSON POST，要求同源和当前管理员授权。stage 锁定选中的版本、平台、仓库身份与摘要。管理员卸载须携带已安装条目中的 id、version、repositoryId 和 instance。服务端持市场写锁核对四项，缺失或已经换源均拒绝。撤销和立即应用带上计划的唯一票据，旧页面不能操作后续新计划。

## 安装、升级和排障

安装包由站点从源仓库的 Releases 下载。暂存、摘要和包结构校验在加载代码前完成。管理员可以选择立即应用，也可以等待运维按原有部署方式重启站点。服务启动时先完成核心数据库初始化，再恢复市场文件事务，最后扫描已生效的扩展。

同一站点的 extensions 与 market 是服务程序旁的相邻目录。更新站点本体时应在停机后一起保留这两个目录、站点数据库和聊天数据。不要把运行目录当作可分发的插件成品。市场文件不放在网站静态资源目录下。

- market/state.json 保存站点订阅、来源归属、待执行计划和公开条目。整份快照先写临时文件再替换。
- market/packages 存放批准的 ZIP，market/transactions 保存尚未提交的文件事务。进程中止后，已记录成功的事务补做归档，其余事务还原原目录。
- market/backups 保存升级前的代码和数据，market/failed 保留未能完成初始化的候选目录，market/uninstalled 保留卸载前的目录。重新安装时核对原来源，不将业务数据交给别的发布者。
- 每个市场插件由站点启动独立工作进程，使用与站点相同的系统账号。管理员仍需信任作者。进程隔离可降低插件异常退出对站点的影响，不能限制同一系统账号本身的文件访问权。

发生失败时先查看「已安装」中的状态和服务端日志。若正在等待的房间或事件使卸载无法进行，先由房主切换场景、处理未完成的业务并检查消息交接。恢复文件事务失败时保留原始目录，核实权限与磁盘状况再重启，不要单独删除业务数据库。

## 社区运营

管理员从插件市场选择版本公开到本站社区。填写推荐理由后该条目优先展示，留空则普通展示。调整推荐理由或公开新版本时需重新确认。下架后游客无法再读取该条目。下架不会卸载插件。取消订阅同时移除该源的公开条目。

市场的 publish 和 unpublish 只改变本站社区，无需向 GitHub 写入。游客可以直接访问 `/community`，页面通过 `GET /api/community` 获取公开快照。登录用户通过 `POST /api/community/review` 提交推荐意见和评论，重新提交会更新本人评价。撤回使用 `POST /api/community/withdraw`。服务端从当前会话识别评价人。读取与评价均不触发对外下载。

## 换源与恢复映射

- MarketState 在无文件时从空市场开始。只接收当前 Format 2 的完整状态，格式不明或损坏时保留原件、包及恢复记录，禁止写入。首次上线不迁移任何旧市场数据。
- MarketPack 的 verify-index 用主站 MarketManifest 严格解析本地目录，不下载或执行附件。首次转换由扩展仓 sdk/market/handoff.mjs 单独生成副本。上线前两仓工作流与工具版本须独立审定。
- 市场页面从 reservations 取得旧绑定的影响摘要，管理员单独提交 replace。MarketService 比对旧绑定与候选，MarketStartup 在暂停投递后复查。MarketFiles 的 fresh 路径跳过旧数据复制。
- SceneEndpoints 在封闭期拒绝请求。建房事务由 MeetingWorkspaceService 和 SceneLifecycle 持有准入租约，已有创建回执先行。SceneCatalog 的选择标识和客户端版本含来源与安装实例，房间切换另核对原代次。
- MarketReplacement 在移动目录前写入 MarketSwitch 准备记录（槽 2），将场景换代、旧待办撤销及提交票据（槽 1）写入同一核心事务。启动时若仅有准备记录，先恢复文件再撤销计划。若已有提交票据，核对候选标记，在独立聊天库按票据终止旧路由及其派生项，保存绑定、完成归档后才清掉两条记录。已知提交对象的补偿失败时隔离该实例和清单内作业，保留恢复票据，整站市场暂停写入，其他场景仍可使用。无法辨明提交对象时停止启动。
- SceneOutboxWorker 在投递前核对当前发件箱实例。SceneWebHub 在成员任务写事务内核对市场插件与房间代次。已全部交接的聊天记录不参与下次换源的归属检查。
- 扩展仓 `sdk/market/publish.mjs` 在全批发布和完整目录、双平台实际字节回读后，以当前所有条目判断引用。旧缓存、链接和回退快照不保留发行。已上架重跑只读核对。
- `sdk/market/github.mjs` 从第一父链上已验证的机器人目录回写提取升版或新增记录，交叉核对仓库、源码和基线版本、正式发行标记、ID、修订及附件清单与字节。沿用发布工作流串行区，两次核对写权限和包含草稿的完整分页列表，先按 ID 删除可变发行，再按原提交条件删除专用标签。任一步失败保留新版、输出清理错误并让发布步骤返回非零，遗留对象需另行核实。

## 作者打包与校验

独立工程使用与站点同版的 MarketPack。市场不要求作者密钥，管理员仍需核实仓库权限和代码来源。

### 从空工程生成两个平台的安装包

以下命令在圆桌仓库根目录用 PowerShell 7 执行。准备 Node.js 24 和 .NET 10 SDK。示例把独立工程和发布成品分别放在两个目录。

```powershell
$project = '.local/hello-scene'
$output = '.local/hello-release'
node sdk/market/cli.mjs init $project --id hello --name '问候'
foreach ($platform in 'win-x64', 'linux-x64') {
    node "$project/build.mjs" $platform
    node sdk/market/cli.mjs pack "$project/dist/$platform" --platform $platform --output $output --market-name '我的场景' --description '向当前房间成员打招呼'
}
node sdk/market/cli.mjs verify $output --id hello
```

- `init` 要求目标目录不存在。生成的工程带本地场景 SDK 包和客户端类型声明，可以离开圆桌仓库单独编译。修改 `client/index.js` 和 `server/StarterScene.cs` 实现界面与服务端动作，维护 `extension.json` 的名称、版本、标签和双端入口。示例界面通过 `greet` 动作读取当前成员的问候语。
- `pack` 只接受干净的构建成品，根目录包含 `extension.json`、`client/` 和 `server/`。不要使用运行中的插件目录。工具拒绝链接、根目录多余文件、数据库和私钥等敏感内容，仍需作者审查实际打包的静态资源和依赖。`--platform` 填目标运行标识，`--output` 指定发布目录。`--market-name`、`--description`、`--release` 分别指定目录名、插件简介和同仓库发行标签。示例默认发行标签为 `hello-v0.1.0`。
- `verify` 会校验目录结构，并逐一核对指定插件的本地附件摘要、压缩包结构、入口、清单和 SDK。成功后目录中有 `hello-0.1.0-win-x64.zip`、`hello-0.1.0-linux-x64.zip` 和 `roundtable-market.json`。验包不会启动插件。
- 再次发布前先把默认分支最新的 `roundtable-market.json` 放入新的发布目录。打包保留其他插件。同版本可追加平台，同一平台的已发布成品不能替换。发布新版本时提升 `extension.json` 的三段正式版本号，重新打包全部目标平台。新版本只包含本次打包的平台，工具拒绝版本回退。

### 游戏市场和公开发布

扩展仓自动发行以该仓 sdk/market 说明为准。以下为独立作者手动发布入口。

只有准备对外发布时才执行 `publish`。作者使用已登录且对目标仓库有发布权限的 GitHub CLI，将下方示例仓库替换为自己的公开仓库。命令先做本地验包，再创建 GitHub Release，上传指定插件各平台 ZIP。不存在的标签由 GitHub 从默认分支创建，发布前请确认默认分支指向预期源码。

```powershell
node sdk/market/cli.mjs publish .local/hello-release --id hello --repo octo-lab/table-scenes
```

手动发布后应核对双平台发行附件与最新完整目录，确认未覆盖其他条目，再更新根目录并回读。

### 目录协议

管理员在市场输入 `https://github.com/octo-lab/table-scenes` 或 `octo-lab/table-scenes`。若默认分支为 `main`，作者可以通过 `https://raw.githubusercontent.com/octo-lab/table-scenes/refs/heads/main/roundtable-market.json` 查看目录原文。站点通过 [GitHub 仓库接口](https://docs.github.com/en/rest/repos/repos#get-a-repository) 取得固定仓库 ID，通过 [内容接口](https://docs.github.com/en/rest/repos/contents#get-repository-content) 读取默认分支的原始 JSON。附件由仓库、发行标签和文件名共同确定，目录不能指定其他下载地址。

Windows 平台包示例如下。摘要以实际附件为准。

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
          "sha256": "01f249fa0c0a9ab68ca09021fec2374dc0e2c2d3eeeb94446378ffa8f4002190"
        }
      ]
    }
  ]
}
```

同仓验证检查正式 Release、目标附件及其 SHA-256，不接受外部下载链接。
