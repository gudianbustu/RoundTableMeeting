import { execFile } from 'node:child_process';
import { readFile } from 'node:fs/promises';
import { win32 } from 'node:path';
import { promisify } from 'node:util';
import { host } from '../../host.mjs';

const execute = promisify(execFile);
let windowsLauncher;
async function resolveWindowsLauncher() {
  // The Windows sidecar exposes agentapi as a batch shim. Invoke its native
  // executable with argv so neither the chat ID nor the prompt passes through cmd.
  const { stdout } = await execute('where.exe', ['agentapi.bat'], { windowsHide: true, timeout: 5000 });
  const shim = await readFile(stdout.trim().split(/\r?\n/)[0], 'utf8');
  const path = shim.match(/^"([^"\r\n]+)"\s+agentapi\s+%\*\s*$/m)?.[1];
  if (!path || !win32.isAbsolute(path) || win32.basename(path).toLowerCase() !== 'language_server.exe') {
    throw Error('未识别 Antigravity 的 agentapi 启动器');
  }
  return path;
}

host.deliver = async (thread, message, signal) => {
  const args = ['send-message', thread, message];
  let executable = 'agentapi';
  if (process.platform === 'win32') {
    windowsLauncher ??= await resolveWindowsLauncher();
    executable = windowsLauncher;
    args.unshift('agentapi');
  }
  await execute(executable, args, { signal, windowsHide: true, timeout: 30000 });
};
host.listen = true;
const { shutdown } = await import('../../participation.mjs');
process.once('SIGTERM', () => { shutdown(); process.exitCode = 0; });
