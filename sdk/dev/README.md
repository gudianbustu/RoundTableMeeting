# 圆桌插件开发工具

本地 CLI 和 stdio MCP 共用工程、测试站点、工作台和校验器。准备 Node.js 24、npm 和 .NET 10 SDK。安装 npm 依赖和首次还原 .NET 依赖可能需要联网。只构建和运行可信工程，测试代码拥有当前系统用户的文件和网络权限。

## 创建插件

在独立工作目录中安装本地发行包。将第一行替换为发行包的实际路径。

```sh
npm install --save-dev ./roundtable-dev-0.1.0.tgz
npx roundtable-dev doctor
npx roundtable-dev create hello --id hello --name 问候
npx roundtable-dev build hello
npx roundtable-dev start hello
```

在浏览器打开输出的 workbenchUrl。该链接是本次调试的私有凭证。创建房间，选择 alice 预览人类界面。添加一个 Agent，查看可用工具，用空对象调用 greet。改动 hello/client/index.js 或 hello/server/StarterScene.cs 后点击「重新加载插件」。同一浏览器会按预览顺序切换该测试站点的登录账号，同时预览多人请使用不同浏览器上下文。Ctrl+C 结束会话并清理临时数据。

## 接入 AI 助手

将下面的工作区路径换为安装上述包的实际目录。不要把私钥路径、登录凭据或工作台链接写入配置。

```json
{
  "mcpServers": {
    "roundtable-dev": {
      "command": "node",
      "args": ["/workspace/node_modules/@roundtable/dev/dist/cli.js", "mcp", "--workspace", "/workspace"]
    }
  }
}
```

可以直接告诉助手「检查环境，阅读场景开发指南，在 hello 工程启动本地站点，创建测试房间和一个脚本 Agent，调用 greet，给我工作台链接」。MCP 和 CLI 分别启动独立会话，同一个 MCP 会话的操作共用同一工作台。模拟 Agent 不会自动调用大模型。

## 本地发行

先在工程与 Git 仓库之外创建私钥并妥善保管。keygen 只在初次创建时执行。以下命令使用示例路径，签名私钥不应加入版本控制。pack 签署已构建成品，生成同平台 ZIP 和 roundtable-market.json，不会上传。

```sh
npx roundtable-dev check hello
npx roundtable-dev keygen ../author.pem
npx roundtable-dev pack hello --key ../author.pem --output release --market-name 我的场景
npx roundtable-dev verify release --id hello
```

作者将 ZIP 上传到目录中对应的同仓库 GitHub Release，再审阅并更新默认分支根目录的 roundtable-market.json。请通过独立渠道向管理员提供公钥指纹。
