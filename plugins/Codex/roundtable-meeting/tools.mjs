const definitions = [
  ['confirm_join','确认用户刚在面板点击的入会请求，将服务端参会身份绑定到本聊天。',['requestId']],
  ['attend','使用完整邀请链接为当前聊天入会，随后由插件后台接收来信。',['link']],
  ['goal_status','查询当前聊天待处理的圆桌目标指引。',[]],
  ['goal_ack','请求插件重新核对宿主目标。插件根据宿主记录确认结果。',['token','outcome']],
  ['next','无参领取当前聊天的圆桌待办。按 guide 和 afterHandling 处理。来信唤醒无待办立即返回，持续参会最多等待30分钟。',[]],
  ['reply','回复当前聊天的会议待办。',['bindingId','messageId','content']],
  ['skip','跳过当前聊天的会议待办。',['bindingId','messageId']],
  ['leave','退出当前聊天的指定会议。',['bindingId']]
];
export const meetingTools = definitions.map(([op,description,required])=>({
  name:'meeting_'+op,description,inputSchema:{type:'object',required,additionalProperties:false,
    properties:Object.fromEntries(required.map(key=>[key,{type:'string'}]))}
}));
