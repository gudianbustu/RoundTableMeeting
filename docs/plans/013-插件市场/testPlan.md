# 插件市场验收

依据[需求](../../需求分析/插件市场.md)、[设计](design.md)和[作者发布指南](impl.md)。在隔离目录运行站点，使用独立数据库、本地默认会议、管理员、普通用户及未登录浏览器。测试来源使用可控 GitHub 响应和真实的签名成品，保留一份能修改业务数据后初始化失败的测试扩展。禁止把测试私钥和站点数据放进发行包。

## 自动化入口

在仓库根目录运行服务端契约、文件事务、工作进程、账号授权和场景回归，以及作者工具测试。

```powershell
dotnet test Server/Tests/RoundTableMeeting.IntegrationTests --artifacts-path .local/market-host --filter "FullyQualifiedName~Market|FullyQualifiedName~AccountSettingsContractTests|FullyQualifiedName~OpenApiDocumentIsGenerated|FullyQualifiedName~SceneContract|FullyQualifiedName~SceneLifecycle|FullyQualifiedName~SceneRoomChanges|FullyQualifiedName~SceneScript"
node --test sdk/market/market.test.mjs
```

在 `Client/roundTableMeeting` 运行客户端单测、构建和浏览器回归。Playwright 使用项目的开发站点和测试身份，需确认本地端口未指向真实业务站点。默认会议应已装入测试宿主，房间用例不能跳过。

```powershell
pnpm exec vitest run src/features/market src/features/authentication src/app/router
pnpm build
pnpm exec playwright test tests/e2e/market.spec.ts --project=chromium
```

## 第一阶段　来源与站点生命周期

- 未登录访问市场应跳转登录并可回到原页。普通成员能搜索和查看已安装列表，所有管理写入应被拒绝，预览也不能触发服务端外联。撤销管理员身份后，用原 Cookie 再试。跨站请求、错误媒体类型均不能改动市场。
- 预览多插件源，未确认时不落库。订阅两个源，按标签、名称、ID 和来源筛选。刷新失败应保留原目录。校验错误仓库、私有仓库、非法地址、异常跳转、同名仓库被替换、公钥更换和重复订阅。首个源安装后，另一个源的同 ID 即使版本更高也不能接管。随站点发布的本地插件同样受保护。
- 核实 4 MiB 目录、256 MiB ZIP、1 GiB 解压总量和 10,000 个归档条目的边界及超限拒绝。拒绝退出目标目录、链接、路径别名、重复文件、缺失入口、夹带业务数据库、清单与批准版本不符、SDK 或平台不匹配的安装包。
- 新装、升级和卸载分别验证等待重启、撤销和立即生效。撤销后清除暂存文件，过期票据不可操作新计划。正在使用的房间、待办、未交接的聊天策略、生命周期事件及发件箱应阻止卸载。安排卸载后再产生新依赖，在实际生效时也应拒绝。异常停机无法确认发件箱时保留插件。
- 取消订阅应保留安装与数据，待执行计划必须先处理。卸载后验证原仓库同一密钥重装可恢复数据，其他来源不可访问。重启后核实失败原因、实际版本、房间和已安装列表一致。

## 第二阶段　独立发行

- 用脚手架构建示例，并在 RoundTableMeeting.Extensions 运行 node --test sdk/market/build-official.test.mjs，用官方构建脚本生成五子棋 Windows 和 Linux 包。按平台合并同一版本，校验目录和每个 ZIP。检查打包目录不含运行数据库和私钥，确认站点未订阅任何源时仍可使用默认会议。
- 演练发布保护和只读工作流。未经明确授权不向 GitHub 写入。真实发布环境另核验默认分支目录、Release 附件、跨平台执行和工作流读权限，区分本地模拟、打包检查与目标系统运行。

## 第三阶段　签名与在线切换

- 替换公钥、签名字段、说明或 ZIP，未签名或验签失败时均不得执行。待生效后再改写 ZIP，立即应用与重启均应拒绝，保留原版本和数据。
- 分别触发进程退出、初始化异常、数据库迁移异常和文件事务中断。核对进程标识、故障隔离、恢复前后数据库内容与市场归属。检查并发调用不会串房间，取消中的调用不会消费下一个结果，未交接事件可继续投递。
- 在真实浏览器的一个标签页打开插件房间并入座，另一页升级至带可识别界面变化的版本。原页面应自动重新挂载，旧版本调用返回 409，刷新后房间代次与席位不变。使用中卸载应拒绝，房主切换至默认会议后再卸载并重装。

## 第四阶段　本站社区

- 订阅后默认不公开。管理员主动公开、添加推荐理由、刷新来源、更新公开版本、取消推荐和下架，验证公开快照和排序。取消订阅应同时移除对应公开条目。
- 游客直接打开社区，核对窄屏显示、推荐顺序及返回登录流程。禁止游客写入。公开 JSON 不得包含其他订阅、安装状态、房间、账号 ID 或管理票据。
- 多用户分别推荐或不推荐、编辑、撤回，确认仅本人评价变化。下架后不可继续提交。同 ID 的不同来源或不同签名者不复用评价。
