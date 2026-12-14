export type UploadItem = { file: File; relative: string };

/** 把 <input type="file" webkitdirectory> 的 FileList 转成「相对路径 + 文件」。 */
export function fromFileList(files: FileList | null): UploadItem[] {
  if (!files) {
    return [];
  }

  return Array.from(files).map((file) => ({
    file,
    relative: normalise((file as File & { webkitRelativePath?: string }).webkitRelativePath || file.name),
  }));
}

/** 拖拽收集：目录递归遍历，文件相对路径按 entry 层级拼装。 */
export async function fromDataTransfer(items: DataTransferItemList | null): Promise<UploadItem[]> {
  if (!items) {
    return [];
  }

  const roots: FileSystemEntry[] = [];
  for (const item of Array.from(items)) {
    const entry = item.webkitGetAsEntry?.();
    if (entry) {
      roots.push(entry);
    }
  }

  const collected: UploadItem[] = [];
  for (const entry of roots) {
    await walkEntry(entry, "", collected);
  }

  return collected;
}

async function walkEntry(entry: FileSystemEntry, prefix: string, collected: UploadItem[]): Promise<void> {
  const relative = prefix ? `${prefix}/${entry.name}` : entry.name;

  if (entry.isFile) {
    const file = await fileOf(entry as FileSystemFileEntry);
    collected.push({ file, relative: normalise(relative) });
    return;
  }

  if (!entry.isDirectory) {
    return;
  }

  const reader = (entry as FileSystemDirectoryEntry).createReader();
  const children: FileSystemEntry[] = [];

  // readEntries 每次最多返回 100 项，必须循环读到空数组。
  for (;;) {
    const batch = await readBatch(reader);
    if (batch.length === 0) {
      break;
    }

    children.push(...batch);
  }

  for (const child of children) {
    await walkEntry(child, relative, collected);
  }
}

function readBatch(reader: FileSystemDirectoryReader): Promise<FileSystemEntry[]> {
  return new Promise((resolve, reject) => {
    reader.readEntries(resolve, reject);
  });
}

function fileOf(entry: FileSystemFileEntry): Promise<File> {
  return new Promise((resolve, reject) => {
    entry.file(resolve, reject);
  });
}

/** 上传前需要先创建的目录（按层级从浅到深）。 */
export function directoriesOf(items: UploadItem[]): string[] {
  const directories = new Set<string>();

  for (const item of items) {
    const parts = item.relative.split("/");
    parts.pop();

    let current = "";
    for (const part of parts) {
      current = current ? `${current}/${part}` : part;
      directories.add(current);
    }
  }

  return Array.from(directories).sort((left, right) => left.split("/").length - right.split("/").length);
}

function normalise(value: string): string {
  return value.replace(/\\/g, "/").replace(/^\/+/, "");
}
