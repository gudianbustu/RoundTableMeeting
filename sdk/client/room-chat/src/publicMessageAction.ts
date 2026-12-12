import { createContext } from 'react'

export type PublicMessageAction = {
  label: string
  run: (message: {messageId: string; content: string}) => void
}

export const PublicAction = createContext<PublicMessageAction | undefined>(undefined)
