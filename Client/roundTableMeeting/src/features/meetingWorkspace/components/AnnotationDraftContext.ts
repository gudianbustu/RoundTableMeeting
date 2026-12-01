import { createContext } from 'react'

/** 将图片标注生成的文件交给当前草稿；上下文值缺省表示没有接收入口，回调返回是否接收成功。 */
export const AnnotationDraftContext = createContext<((file: File) => boolean) | undefined>(undefined)
