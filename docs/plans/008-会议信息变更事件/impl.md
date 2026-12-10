# 会议信息实现

MeetingWorkspaceService 校验创建者和字段并保存修改，通过 MeetingInformationChanged 发布本场在会人类的 UpdateMeetingInfo。服务端分发时读取当前有权查看的名称和说明。

会议网页收到指令后刷新会议详情。其他页面或恢复连接的页面通过现有查询读取已保存的资料。创建会议的原始幂等回执与编辑后的资料分别保存。

[总体设计](design.md) · [集成测试](../../../Server/Tests/RoundTableMeeting.IntegrationTests/MeetingInformationTests.cs)

打开其他会议或列表页时，账号订阅也会收到 UpdateMeetingInfo，并按会议 ID 更新列表名称；历史入口仅对仍有权读取的账号同步。
