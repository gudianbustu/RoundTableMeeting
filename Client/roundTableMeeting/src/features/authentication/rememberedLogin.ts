const storageKey = 'roundtable.rememberedLogin'

/** 当前浏览器保存的登录账号和服务端签发的密码密文。 */
export type RememberedLogin = { username: string; encryptedPassword: string }

/** 读取已保存的登录凭据，存储不可用时允许普通登录。 */
export function readRememberedLogin(): RememberedLogin | undefined {
  try {
    const value = JSON.parse(localStorage.getItem(storageKey) ?? 'null')
    if (typeof value?.username === 'string' && value.username && typeof value.encryptedPassword === 'string' && value.encryptedPassword) return value
  } catch { /* 浏览器可能禁用持久存储。 */ }
}

/** 写入或清除本设备保存的登录凭据。 */
export function saveRememberedLogin(value?: RememberedLogin) {
  try {
    if (value) localStorage.setItem(storageKey, JSON.stringify(value))
    else localStorage.removeItem(storageKey)
  } catch { /* 持久存储失败时，本次登录仍然有效。 */ }
}
