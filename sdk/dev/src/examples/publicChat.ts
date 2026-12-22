import type { SceneChatMessage, SceneClient } from '../../../../Client/roundtable-scene-sdk/index.js'

/** @type {import('../sdk/scene').SceneModule['mount']} */
export function mount(root: HTMLElement, client: SceneClient): () => void {
    // 与问候样例相同的入口签名。这里只使用以 chat_ 开头的房间聊天操作，可放在任何场景中。
    const panel = document.createElement('section');
    panel.style.cssText = 'display: flex; flex-direction: column; gap: .75rem; margin: 2rem; font: 1rem system-ui';
    const heading = document.createElement('h1');
    heading.style.cssText = 'font: 600 1.25rem system-ui; margin: 0';
    heading.textContent = '公屏';
    const earlier = document.createElement('button');
    earlier.type = 'button';
    earlier.textContent = '读取更早的消息';
    const list = document.createElement('ol');
    list.setAttribute('aria-label', '公屏消息');
    list.style.cssText = 'margin: 0; padding-left: 1.5rem; display: flex; flex-direction: column; gap: .25rem; overflow-wrap: anywhere';
    // 读取和发送的状态分开显示：一次发送失败不会被成功的补读抹掉。
    const statusStyle = 'margin: 0; min-height: 1.5em';
    const readStatus = document.createElement('p');
    readStatus.setAttribute('role', 'status');
    readStatus.setAttribute('aria-label', '读取状态');
    readStatus.style.cssText = statusStyle;
    const sendStatus = document.createElement('p');
    sendStatus.setAttribute('role', 'status');
    sendStatus.setAttribute('aria-label', '发送状态');
    sendStatus.style.cssText = statusStyle;
    const composer = document.createElement('div');
    composer.style.cssText = 'display: flex; gap: .5rem';
    const input = document.createElement('input');
    input.type = 'text';
    input.placeholder = '输入公屏消息';
    input.setAttribute('aria-label', '公屏消息');
    input.style.cssText = 'flex: 1';
    // 场景 iframe 的沙箱不含 allow-forms，不能依赖表单提交，改用按钮和回车。
    const send = document.createElement('button');
    send.type = 'button';
    send.textContent = '发送';
    composer.append(input, send);
    panel.append(heading, earlier, list, readStatus, sendStatus, composer);
    root.replaceChildren(panel);
    const messages = new Map<string, SceneChatMessage>();
    let oldest: string | undefined;
    let newest: string | undefined;
    let hasEarlier = false;
    let running = false;
    let again = false;
    let active = true;
    let sending = false;
    let pending: { submissionId: string; content: string } | undefined;
    // 只展示公屏文字：公屏、没有收件人且正文非空。私聊和纯附件消息不显示，但分页游标仍取原始页的首尾 id。
    const isPublicText = (message: SceneChatMessage) =>
        message.visibility === 'public' && message.recipient === null && typeof message.content === 'string' && message.content.trim() !== '';
    const render = () => {
        const rows = [...messages.values()].sort((a, b) => a.sequence - b.sequence);
        list.replaceChildren(...rows.map(message => {
            const item = document.createElement('li');
            const author = document.createElement('strong');
            author.textContent = message.authorKind === 'system' ? '系统' : message.authorDisplayName;
            item.append(author, document.createTextNode('：' + message.content));
            return item;
        }));
        earlier.disabled = !hasEarlier;
    };
    // 按 id 去重：分页、事件触发的补读和发送结果可能重复给出同一条消息。
    const receive = (rows: readonly SceneChatMessage[]) => {
        for (const row of rows)
            if (isPublicText(row))
                messages.set(row.id, row);
        render();
    };
    // 失败只显示固定文字：宿主错误正文（状态码、Problem Details、网络错误）不直接展示给成员。
    async function refresh(): Promise<void> {
        // 卸载后不再向宿主发送任何请求。
        if (!active)
            return;
        if (running) {
            again = true;
            return;
        }
        running = true;
        try {
            while (active) {
                again = false;
                let first = !newest;
                let more = true;
                let failed = false;
                while (active && more) {
                    try {
                        // 首读不带游标，得到宿主默认大小（100 条）的最新一页；之后用 after 读取比已显示内容更新的消息。
                        const page = await client.action('chat_historyPage', first ? {} : { after: newest });
                        if (!active)
                            return;
                        more = !first && page.hasMore && page.items.length > 0;
                        if (!oldest) {
                            oldest = page.items[0]?.id;
                            hasEarlier = page.hasMore;
                        }
                        receive(page.items);
                        newest = page.items.at(-1)?.id ?? newest;
                        first = false;
                    }
                    catch {
                        // 本轮到此为止；期间排队的刷新仍会进入下一轮。
                        if (active)
                            readStatus.textContent = '读取失败，稍后重试。';
                        failed = true;
                        break;
                    }
                }
                if (!failed)
                    readStatus.textContent = '';
                if (!again)
                    break;
            }
        }
        finally {
            running = false;
        }
    }
    async function loadEarlier(): Promise<void> {
        if (!active || !oldest)
            return;
        try {
            const page = await client.action('chat_historyPage', { before: oldest });
            if (!active)
                return;
            oldest = page.items[0]?.id ?? oldest;
            hasEarlier = page.hasMore;
            receive(page.items);
            readStatus.textContent = '';
        }
        catch {
            if (active)
                readStatus.textContent = '读取失败，稍后重试。';
        }
    }
    async function submit(): Promise<void> {
        // 卸载后旧面板上的按钮和回车不再向宿主发送；发送在途时按钮已禁用，回车也不再进入，避免同一条重复提交。
        if (!active || sending)
            return;
        const content = input.value.normalize('NFC').trim();
        if (!content)
            return;
        // 原文重试复用同一个 submissionId，并且整个请求保持一致；改稿必须换新标识，否则服务端以“该标识已用于其他正文”拒绝。
        // 这里只有正文；带附件、引用、候选或收件人时，它们同属请求的一部分，重试时原样保留。
        if (!pending || pending.content !== content)
            pending = { submissionId: crypto.randomUUID(), content };
        const attempt = pending;
        sending = true;
        send.disabled = true;
        try {
            const message = await client.action('chat_send', { submissionId: attempt.submissionId, content: attempt.content });
            // 卸载后不再更新界面。
            if (!active)
                return;
            receive([message]);
            pending = undefined;
            // 发送期间可能已经开始写下一条：只在输入框仍是已发送正文时才清空，避免吞掉新稿。
            if (input.value.normalize('NFC').trim() === attempt.content)
                input.value = '';
            sendStatus.textContent = '';
        }
        catch {
            // 不显示宿主错误正文；原文和标识都保留，可以直接重试。
            if (active)
                sendStatus.textContent = '发送失败，原文已保留，可重试。';
        }
        finally {
            sending = false;
            send.disabled = false;
        }
    }
    send.addEventListener('click', () => void submit());
    // 输入法组词中的回车用于确认候选字，不是发送。
    input.addEventListener('keydown', event => {
        if (event.key === 'Enter' && !event.isComposing && !send.disabled)
            void submit();
    });
    earlier.addEventListener('click', () => void loadEarlier());
    let initial = true;
    const stops = [
        // message.appended 的 payload 只有 id 和 content，只用来触发补读，不直接渲染。
        client.onEvent(event => { if (event.name === 'message.appended') void refresh(); }),
        // SDK 在订阅时立即回调当前状态；首次回调不补读，之后恢复到 connected 时再补读，断线期间没有事件也不会漏消息。
        client.onConnectionStateChanged(state => { const current = initial; initial = false; if (!current && state === 'connected') void refresh(); }),
    ];
    void refresh();
    return () => { active = false; stops.forEach(stop => stop()); root.replaceChildren(); };
}
