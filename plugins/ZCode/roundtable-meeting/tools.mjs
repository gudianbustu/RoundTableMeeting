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

const uuid = {type:'string', format:'uuid'};
const sendProperties = {
  room, clientSubmissionId:{...uuid, description:'本次发送的标识，重试同一消息时复用。'},
  content:{type:'string'}, attachmentIds:{type:'array', items:uuid, uniqueItems:true},
  replyToMessageId:uuid,
  candidates:{type:'array', description:'个人点名的位置和长度按 UTF-16 计算。', items:{
    type:'object', properties:{participantId:uuid, startOffset:{type:'integer',minimum:0}, length:{type:'integer',minimum:2}},
    required:['participantId','startOffset','length'], additionalProperties:false
  }}
};
const sendSchema = {type:'object', required:['room','clientSubmissionId','content'], additionalProperties:false};
export const chatTools = [
  {name:'chat_send_public_message', description:'向当前房间的公屏发送消息。',
    inputSchema:{...sendSchema, properties:sendProperties}},
  {name:'chat_send_private_message', description:'向一名在会成员发送私聊，用成员 ID 或唯一房间昵称指定对方。',
    inputSchema:{...sendSchema, properties:{...sendProperties, recipientParticipantId:uuid, recipientDisplayName:{type:'string'}},
      anyOf:[{required:['recipientParticipantId']},{required:['recipientDisplayName']}]}},
  {name:'chat_history', description:'按 messageId、个人可见位序 sequence 或闭区间 fromSequence 和 toSequence 查询，三者选一。默认最近 5 条，每页最多 10 条。续页保留范围并将 nextBeforeSequence 传入 beforeSequence。',
    annotations:{readOnlyHint:true}, inputSchema:{type:'object', required:['room'], additionalProperties:false,
      properties:{room,messageId:uuid,sequence:{type:'integer',minimum:1},
        fromSequence:{type:'integer',minimum:1},toSequence:{type:'integer',minimum:1},
        beforeSequence:{type:'integer',minimum:1},limit:{type:'integer',minimum:1,maximum:10,default:5}}}}
];
