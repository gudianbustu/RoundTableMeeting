import { FeedbackNotice } from '@/shared/FeedbackNotice'
import { Button, Checkbox, Form, Input } from 'antd'
import { readRememberedLogin, saveRememberedLogin } from '../rememberedLogin'
import { useEffect, useState } from 'react'
import type { ApiError } from '@/api/errors/ApiError'
import type { LoginInput } from '../types/authentication'

/** 渲染登录表单并将 API 字段错误映射到 Ant Design 字段 */
export function LoginForm({ onSubmit, loading, error, registration = false }: { registration?: boolean; onSubmit: (values: LoginInput) => Promise<void>; loading: boolean; error?: ApiError }) {
  const [form] = Form.useForm<LoginInput>()
  const [saved, setSaved] = useState(() => registration ? undefined : readRememberedLogin())
  const [remember, setRemember] = useState(Boolean(saved))
  const username = Form.useWatch('username', form)
  const canUseSaved = remember && saved && username === saved.username

  const forget = () => {
    saveRememberedLogin()
    setSaved(undefined)
    setRemember(false)
  }
  useEffect(() => {
    const fieldErrors = error?.fieldErrors
    form.setFields([
      { name: 'username', errors: fieldErrors?.username ?? [] },
      { name: 'password', errors: fieldErrors?.password ?? [] },
    ])
  }, [error, form])

  const submit = async (values: LoginInput) => {
    const encryptedPassword = canUseSaved && !values.password ? saved.encryptedPassword : undefined
    try {
      await onSubmit(remember ? { ...values, password: values.password ?? '', remember, encryptedPassword } : values)
    } catch (failure) {
      form.resetFields(['password'])
      if (encryptedPassword && (failure as ApiError)?.status === 401) {
        if (readRememberedLogin()?.encryptedPassword === encryptedPassword) saveRememberedLogin()
        setSaved(undefined)
      }
    }
  }
  const errorMessage = error?.code === 'username_conflict' ? '用户名已被使用，请换一个。' : error?.code === 'unsupported_media_type'
    ? '请求格式不受支持，请刷新页面后重试。'
    : error?.code === 'invalid_credentials'
      ? '账号或密码错误。'
      : error?.code === 'validation_failed'
        ? '请检查输入信息。'
        : error?.kind === 'network'
          ? '服务暂时不可访问，请稍后重试。'
          : error?.kind === 'unknown' || error?.kind === 'problemDetails'
            ? '请求未能完成，请稍后重试。'
            : undefined

  return <Form form={form} initialValues={{ username: saved?.username }} layout="vertical" onFinish={submit} requiredMark={false}>
    <Form.Item label="用户名" name="username" rules={[{ required: true, message: '请输入用户名。' }]}>
      <Input placeholder="请输入用户名" autoComplete="username" maxLength={registration ? 64 : 128} />
    </Form.Item>
    <Form.Item className="signin-password" label="密码" name="password" rules={[{ required: !canUseSaved, message: '请输入密码。' }]}>
      <Input.Password placeholder={registration ? '请设置密码' : canUseSaved ? '已记住密码，可直接登录' : '请输入密码'} status={error?.code === 'invalid_credentials' ? 'error' : undefined} autoComplete={registration ? 'new-password' : 'current-password'} maxLength={256} />
    </Form.Item>
    {!registration && <Checkbox className="signin-remember" checked={remember} disabled={loading} onChange={event => {
      if (event.target.checked) setRemember(true)
      else forget()
    }}>记住我</Checkbox>}
    <div className="signin-feedback" aria-live="polite">
      {errorMessage && <FeedbackNotice title={errorMessage} />}
    </div>
    <Button type="primary" htmlType="submit" loading={loading} disabled={loading} block>{registration ? '注册并开始使用' : '登录'}</Button>
  </Form>
}
