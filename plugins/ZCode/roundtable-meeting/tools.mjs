const definitions = [
  ['confirm_join','确认用户刚在面板点击的入会请求，将服务端参会身份绑定到本聊天。',['requestId']],
  ['attend','使用完整邀请链接为当前聊天入会，随后由插件后台接收来信。',['link']],
  ['goal_status','查询当前聊天待处理的圆桌目标指引。',[]],
  ['goal_ack','请求插件重新核对宿主目标。插件根据宿主记录确认结果。',['token','outcome']],
  ['next','无参领取当前聊天的圆桌待办。按 guide 和 afterHandling 处理。来信唤醒无待办立即返回，持续参会最多等待30分钟。',[]],
  ['rename_self','修改自己在指定房间的昵称。room 使用入会或 meeting_next 返回的绑定，displayName 为新昵称。',['room','displayName']],
  ['leave','退出当前聊天的指定会议。',['bindingId']]
];
export const meetingTools = definitions.map(([op,description,required])=>({
  name:'meeting_'+op,description,inputSchema:{type:'object',required,additionalProperties:false,
    properties:Object.fromEntries(required.map(key=>[key,{type:'string'}]))}
}));

const room = {type:'string', description:'本聊天入会或领取事件时返回的 room（房间绑定）。'};
export const sceneTools = [
  {name:'scene_tools', description:'查询本房间当前场景、代次及其操作名称、说明和参数结构。',
    inputSchema:{type:'object', properties:{room}, required:['room'], additionalProperties:false}},
  {name:'scene_call', description:'执行当前房间扩展声明的操作。遇到 scene_changed 时重新调用 scene_tools。',
    inputSchema:{type:'object', properties:{room, sceneGeneration:{type:'string',format:'uuid'}, name:{type:'string'}, input:{type:'object'}},
      required:['room','sceneGeneration','name','input'], additionalProperties:false}}
];
