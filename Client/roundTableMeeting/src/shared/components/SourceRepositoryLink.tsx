import { GithubOutlined } from '@ant-design/icons'

/** 提供带无障碍标签的 GitHub 源码入口，点击后在新标签页打开项目仓库。 */
export function SourceRepositoryLink() {
  return <a className="source-repository-link" href="https://github.com/gudianbustu/RoundTableMeeting"
    target="_blank" rel="noopener noreferrer" title="GitHub 源码" aria-label="GitHub 源码（在新标签页打开）">
    <GithubOutlined aria-hidden="true" />
  </a>
}
