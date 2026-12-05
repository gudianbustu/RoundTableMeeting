import { randomUUID } from 'node:crypto';
import { homedir } from 'node:os';
import { join } from 'node:path';

let context;
export function connect(ctx) { context = ctx; }
export const host = {
  stableChatId:true,
  directory: join(process.env.DSH_HOME || join(homedir(), '.dsh'), 'plugin-data', 'roundtable-meeting'),
  async deliver(thread, text, signal) {
    let agent = context.agents.get(thread);
    if (!agent) agent = (await context.agents.resume({ resumeSessionId: thread })).agent;
    if (agent?.id !== thread) throw Error('无法恢复原聊天');
    signal?.throwIfAborted();
    await agent.followup({ id:randomUUID(), role:'user', content:[{type:'text',text}], source:{kind:'user'} });
  },
  readGoal(thread, objective, phase) {
    const goals = context.get('goals');
    const agent = context.agents.get(thread);
    if (!goals || !agent) {
      if (phase === 'closing') return { unavailable:true };
      return { manual:true };
    }
    let goal = goals.get(agent);
    if (phase === 'closing') {
      if (goal?.objective === objective && goal.phase !== 'complete') {
        goals.clear(agent, { id:goal.id, revision:goal.revision });
      }
      return null;
    }
    if (!goal || goal.phase === 'complete') goal = goals.create(agent, { objective, maxGoalRounds:256 }) ?? goals.get(agent);
    if (goal?.objective === objective && goal.phase === 'paused') goal = goals.resume(agent,{id:goal.id,revision:goal.revision}) ?? goals.get(agent);
    return goal ? {objective:goal.objective,status:'active'} : {manual:true};
  }
};
