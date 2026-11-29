# RoundTableMeeting.Repository.Sqlite 目录指南

这个项目负责把会议、账号、消息等数据存入 SQLite，并提供读取和维护这些数据的代码。找一次具体的读写操作，从 `Repositories/` 开始；想看某个实体对应哪张表，从 `Database/Configurations/` 开始。

| 目录 | 这里放什么 | 项目中的例子 |
| --- | --- | --- |
| [Configuration/](Configuration/) | 数据库连接配置。改连接字符串的校验、数据库文件路径的解析时看这里。 | `SqliteDatabaseOptions` 校验连接字符串，`SqlitePathResolver` 解析数据库目录。 |
| [Database/](Database/) | 整个数据库共用的基础设施，包括 EF Core 上下文、供迁移工具使用的上下文工厂、连接拦截器、启动初始化和可用性检查。 | `RoundTableMeetingDbContext` 是 EF 访问数据库的入口，`SqliteDatabaseInitializer` 在启动时应用迁移。 |
| [Database/Configurations/](Database/Configurations/) | 实体与表的映射。指定表名、列、主键、索引和关系时看这里。 | `UserAccountConfiguration` 定义账号实体的映射。 |
| [Database/Models/](Database/Models/) | SQLite 仓储内部使用的记录类型。 | `AvatarColorAssignment` 保存数据库触发器分配的参会者头像颜色槽位。 |
| [Migrations/](Migrations/) | 已有数据库升级到新结构的步骤，包括各次 EF Core 迁移、对应的设计器文件和最新模型快照。 | 给账号表增加管理员字段的升级步骤在 `20260911063339_AddUserAccountAdmin.cs`。 |
| [Repositories/](Repositories/) | 会议、账号、消息等数据的具体读写实现。各仓储通过 EF Core 实现领域仓储接口。 | `MeetingRepository` 按会议码查会议；`MessageVisibilityRepository` 查询某位参会人可见的消息。 |
| [UnitOfWork/](UnitOfWork/) | 登记实体的新增、修改、删除，并将这些待保存的变更一次提交给 EF Core。 | `UnitOfWorkImpl` 实现项目的工作单元接口，`EfUnitOfWorkCore` 处理实体状态并调用 `SaveChangesAsync`。 |
| [Transactions/](Transactions/) | 把一个操作中的多个数据库步骤放进同一事务，协调工作单元提交，并在失败时处理回滚。 | `AccountTransactionRunner` 和 `MeetingTransactionRunner` 分别供账号、会议操作使用。 |
| [Services/](Services/) | 有明确维护目的的数据库操作，例如按会议清理关联数据、恢复消息事件投递。 | `MessageCleanupService` 按会议清理消息数据；`MessageEventRecoveryService` 恢复指定投递。 |
| [Properties/](Properties/) | 对整个程序集生效的声明。 | `AssemblyInfo.cs` 允许仓储测试项目访问内部类型。 |

## 常见任务从哪里看

- **修改账号表结构**：在 `Database/Configurations/` 找账号映射，在 `Migrations/` 找已有数据库如何升级。数据库文件放在哪里则由根目录下的 `Configuration/` 负责。
- **追一次写入**：先看 `Repositories/` 的具体方法。有些方法登记或查询数据，有些会立即执行 SQL，头像上传由应用服务通过账号事务执行器统一提交。沿调用链看到工作单元时，去 `UnitOfWork/` 看待保存的实体何时写入；看到事务执行器时，去 `Transactions/` 看哪些步骤一起提交或回滚。
- **查项目依赖或程序集扫描入口**：根目录的 `RoundTableMeeting.Repository.Sqlite.csproj` 声明项目和包依赖，`AssemblyMarker.cs` 用来定位这个程序集。
