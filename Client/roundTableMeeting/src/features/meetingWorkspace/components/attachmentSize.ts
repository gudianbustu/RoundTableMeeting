/** 把字节数转换为附件界面使用的 B、KB 或 MB 文案；KB 按 1024 字节换算，MB 按一百万字节换算。 */
export const sizeLabel = (bytes: number) => bytes >= 1_000_000 ? `${(bytes / 1_000_000).toFixed(1)} MB` : bytes >= 1024 ? `${Math.round(bytes / 1024)} KB` : `${bytes} B`
