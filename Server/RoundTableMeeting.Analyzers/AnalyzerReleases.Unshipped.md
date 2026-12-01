### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|-------
RTM0001 | Structure | Error | 每个手写 C# 文件最多声明一个顶层类型
RTM0002 | Documentation | Error | 生产代码的类型与可见成员必须提供中文 XML 文档
RTM0003 | Architecture | Error | Controller 必须通过服务访问仓储和数据库
RTM0004 | Architecture | Error | 各仓储的 EF 实体须定义在 Domain，映射目录只允许声明实体映射类
RTM0005 | Architecture | Error | 仓储项目禁止服务实现
RTM0006 | Architecture | Error | Application 项目禁止仓储实现
RTM0007 | Architecture | Error | Abstraction/Services 及其子目录只允许声明 I…Service 接口
