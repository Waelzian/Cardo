package serveragent

import (
	"archive/tar"
	"archive/zip"
	"compress/gzip"
	"fmt"
	"io"
	"io/fs"
	"os"
	"path"
	"path/filepath"
	"strings"
)

const (
	maxExtractEntries = 20000
	maxExtractBytes   = int64(2) << 30
)

type rootedSource struct {
	// rel 是相对文件根目录的路径，用来通过 os.Root 访问。
	rel string
	// name 是压缩包内的顶层名称（源文件/目录的基名）。
	name string
}

// writeArchive 在文件根目录内创建 tar.gz 或 zip；符号链接按链接写入，不展开。
func writeArchive(root *os.Root, sources []rootedSource, destRel, format string) error {
	if len(sources) == 0 {
		return &agentError{code: "invalid_request", message: "没有要压缩的路径"}
	}

	file, err := root.Create(destRel)
	if err != nil {
		return fmt.Errorf("创建压缩包失败: %w", err)
	}
	defer file.Close()

	switch format {
	case "zip":
		return writeZip(file, root, sources)
	case "tar.gz", "tgz":
		return writeTarGz(file, root, sources)
	default:
		return &agentError{code: "invalid_request", message: "不支持的压缩格式: " + format}
	}
}

func writeTarGz(destination io.Writer, root *os.Root, sources []rootedSource) error {
	gzipWriter := gzip.NewWriter(destination)
	tarWriter := tar.NewWriter(gzipWriter)

	for _, source := range sources {
		err := walkRoot(root, source.rel, func(rel string, info fs.FileInfo) error {
			name, err := archiveEntryName(source, rel)
			if err != nil {
				return err
			}

			link := ""
			if info.Mode()&os.ModeSymlink != 0 {
				target, err := root.Readlink(rel)
				if err != nil {
					return err
				}
				link = target
			}

			header, err := tar.FileInfoHeader(info, link)
			if err != nil {
				return err
			}

			header.Name = name
			if info.IsDir() {
				header.Name += "/"
			}

			if err := tarWriter.WriteHeader(header); err != nil {
				return err
			}

			if info.Mode().IsRegular() {
				return copyRootFile(root, rel, tarWriter, info.Size())
			}

			return nil
		})
		if err != nil {
			return err
		}
	}

	if err := tarWriter.Close(); err != nil {
		return err
	}

	return gzipWriter.Close()
}

func writeZip(destination io.Writer, root *os.Root, sources []rootedSource) error {
	zipWriter := zip.NewWriter(destination)

	for _, source := range sources {
		err := walkRoot(root, source.rel, func(rel string, info fs.FileInfo) error {
			name, err := archiveEntryName(source, rel)
			if err != nil {
				return err
			}

			if info.IsDir() {
				name += "/"
			}

			header, err := zip.FileInfoHeader(info)
			if err != nil {
				return err
			}

			header.Name = name
			header.Method = zip.Deflate
			header.Modified = info.ModTime()

			writer, err := zipWriter.CreateHeader(header)
			if err != nil {
				return err
			}

			switch {
			case info.Mode()&os.ModeSymlink != 0:
				target, err := root.Readlink(rel)
				if err != nil {
					return err
				}
				_, err = io.WriteString(writer, target)
				return err
			case info.Mode().IsRegular():
				return copyRootFile(root, rel, writer, info.Size())
			default:
				return nil
			}
		})
		if err != nil {
			return err
		}
	}

	return zipWriter.Close()
}

func copyRootFile(root *os.Root, rel string, destination io.Writer, size int64) error {
	source, err := root.Open(rel)
	if err != nil {
		return err
	}
	defer source.Close()

	written, err := io.Copy(destination, io.LimitReader(source, size))
	if err != nil {
		return err
	}

	if written != size {
		return fmt.Errorf("读取 %s 时文件长度发生变化", rel)
	}

	return nil
}

// walkRoot 深度优先遍历目录；visit 对目录本身先调用一次，再遍历子项。
func walkRoot(root *os.Root, rel string, visit func(rel string, info fs.FileInfo) error) error {
	info, err := root.Lstat(rel)
	if err != nil {
		return err
	}

	if err := visit(rel, info); err != nil {
		return err
	}

	if !info.IsDir() {
		return nil
	}

	directory, err := root.Open(rel)
	if err != nil {
		return err
	}
	defer directory.Close()

	entries, err := directory.ReadDir(-1)
	if err != nil {
		return err
	}

	for _, entry := range entries {
		child := entry.Name()
		if rel != "." && rel != "" {
			child = filepath.Join(rel, entry.Name())
		}

		if err := walkRoot(root, child, visit); err != nil {
			return err
		}
	}

	return nil
}

func archiveEntryName(source rootedSource, rel string) (string, error) {
	if rel == source.rel || rel == "." {
		return source.name, nil
	}

	relative, err := filepath.Rel(source.rel, rel)
	if err != nil {
		return "", err
	}

	return path.Join(source.name, filepath.ToSlash(relative)), nil
}

// extractArchive 解压到文件根目录内的目标目录，拒绝绝对路径、父目录逃逸与特殊文件。
func extractArchive(root *os.Root, archiveRel, destRel, format string) error {
	file, err := root.Open(archiveRel)
	if err != nil {
		return fmt.Errorf("打开压缩包失败: %w", err)
	}
	defer file.Close()

	info, err := file.Stat()
	if err != nil {
		return err
	}

	switch format {
	case "zip":
		return extractZip(file, info.Size(), root, destRel)
	case "tar.gz", "tgz":
		gzipReader, err := gzip.NewReader(file)
		if err != nil {
			return fmt.Errorf("压缩包不是有效的 gzip: %w", err)
		}
		defer gzipReader.Close()
		return extractTar(gzipReader, root, destRel)
	default:
		return &agentError{code: "invalid_request", message: "不支持的压缩格式: " + format}
	}
}

func extractTar(source io.Reader, root *os.Root, destRel string) error {
	reader := tar.NewReader(source)

	var entries int
	var total int64

	for {
		header, err := reader.Next()
		if err == io.EOF {
			return nil
		}
		if err != nil {
			return fmt.Errorf("读取 tar 失败: %w", err)
		}

		entries++
		if entries > maxExtractEntries {
			return &agentError{code: "invalid_request", message: "压缩包条目过多"}
		}

		name, err := safeArchiveName(header.Name)
		if err != nil {
			return err
		}

		if name == "" {
			continue
		}

		target := joinRel(destRel, name)

		switch header.Typeflag {
		case tar.TypeDir:
			if err := root.MkdirAll(target, 0o755); err != nil {
				return err
			}

		case tar.TypeSymlink:
			if err := validateLinkTarget(header.Linkname); err != nil {
				return err
			}

			if err := root.MkdirAll(parentRel(target), 0o755); err != nil {
				return err
			}

			if err := root.Symlink(header.Linkname, target); err != nil {
				return fmt.Errorf("创建符号链接失败: %w", err)
			}

		case tar.TypeReg, tar.TypeRegA:
			total += header.Size
			if total > maxExtractBytes {
				return &agentError{code: "invalid_request", message: "解压内容超过 2GB 上限"}
			}

			if err := writeRootFile(root, target, reader, header.Size, fs.FileMode(header.Mode).Perm()); err != nil {
				return err
			}

		default:
			// 设备、FIFO 等特殊文件一律跳过，避免在服务器上创建危险节点。
			continue
		}
	}
}

func extractZip(file *os.File, size int64, root *os.Root, destRel string) error {
	reader, err := zip.NewReader(file, size)
	if err != nil {
		return fmt.Errorf("读取 zip 失败: %w", err)
	}

	if len(reader.File) > maxExtractEntries {
		return &agentError{code: "invalid_request", message: "压缩包条目过多"}
	}

	var total int64
	for _, entry := range reader.File {
		name, err := safeArchiveName(entry.Name)
		if err != nil {
			return err
		}

		if name == "" {
			continue
		}

		target := joinRel(destRel, name)

		mode := entry.Mode()

		switch {
		case entry.FileInfo().IsDir():
			if err := root.MkdirAll(target, 0o755); err != nil {
				return err
			}

		case mode&os.ModeSymlink != 0:
			payload, err := readZipEntry(entry, 4096)
			if err != nil {
				return err
			}

			link := string(payload)
			if err := validateLinkTarget(link); err != nil {
				return err
			}

			if err := root.MkdirAll(parentRel(target), 0o755); err != nil {
				return err
			}

			if err := root.Symlink(link, target); err != nil {
				return fmt.Errorf("创建符号链接失败: %w", err)
			}

		default:
			total += int64(entry.UncompressedSize64)
			if total > maxExtractBytes {
				return &agentError{code: "invalid_request", message: "解压内容超过 2GB 上限"}
			}

			body, err := entry.Open()
			if err != nil {
				return err
			}

			err = writeRootFile(root, target, body, int64(entry.UncompressedSize64), mode.Perm())
			body.Close()
			if err != nil {
				return err
			}
		}
	}

	return nil
}

func readZipEntry(entry *zip.File, limit int64) ([]byte, error) {
	body, err := entry.Open()
	if err != nil {
		return nil, err
	}
	defer body.Close()

	return io.ReadAll(io.LimitReader(body, limit))
}

func writeRootFile(root *os.Root, rel string, source io.Reader, size int64, mode fs.FileMode) error {
	if mode == 0 {
		mode = 0o644
	}

	if err := root.MkdirAll(parentRel(rel), 0o755); err != nil {
		return err
	}

	file, err := root.OpenFile(rel, os.O_WRONLY|os.O_CREATE|os.O_TRUNC, mode)
	if err != nil {
		return fmt.Errorf("创建文件失败: %w", err)
	}

	written, copyErr := io.Copy(file, io.LimitReader(source, size))
	closeErr := file.Close()

	if copyErr != nil {
		return copyErr
	}
	if closeErr != nil {
		return closeErr
	}
	if written != size {
		return fmt.Errorf("解压 %s 时写入长度不一致", rel)
	}

	return nil
}

func parentRel(rel string) string {
	parent := path.Dir(filepath.ToSlash(rel))
	if parent == "." || parent == "/" {
		return "."
	}

	return parent
}

func joinRel(destRel, name string) string {
	if destRel == "." || destRel == "" {
		return filepath.FromSlash(name)
	}

	return filepath.Join(destRel, filepath.FromSlash(name))
}

// safeArchiveName 把条目名归一化为相对路径，并拒绝一切逃逸写法。
func safeArchiveName(name string) (string, error) {
	value := strings.TrimSpace(strings.ReplaceAll(name, "\\", "/"))
	value = strings.TrimPrefix(value, "./")

	if value == "" || value == "." {
		return "", nil
	}

	if strings.ContainsRune(value, 0) || strings.HasPrefix(value, "/") || filepath.IsAbs(value) {
		return "", &agentError{code: "invalid_request", message: "压缩包包含绝对路径"}
	}

	clean := path.Clean(value)
	if clean == "." {
		return "", nil
	}

	if clean == ".." || strings.HasPrefix(clean, "../") {
		return "", &agentError{code: "invalid_request", message: "压缩包包含父目录逃逸路径"}
	}

	if len(clean) > 2 && clean[1] == ':' {
		return "", &agentError{code: "invalid_request", message: "压缩包包含盘符路径"}
	}

	return clean, nil
}

func validateLinkTarget(target string) error {
	value := strings.TrimSpace(target)
	if value == "" || strings.ContainsRune(value, 0) || strings.HasPrefix(value, "/") || filepath.IsAbs(value) {
		return &agentError{code: "invalid_request", message: "压缩包包含非法符号链接"}
	}

	clean := path.Clean(strings.ReplaceAll(value, "\\", "/"))
	if clean == ".." || strings.HasPrefix(clean, "../") {
		return &agentError{code: "invalid_request", message: "符号链接指向文件根目录之外"}
	}

	return nil
}

func archiveFormatByName(name, fallback string) string {
	value := strings.ToLower(fallback)
	if value != "" {
		return value
	}

	switch {
	case strings.HasSuffix(name, ".zip"):
		return "zip"
	default:
		return "tar.gz"
	}
}

// detectArchiveFormat 按扩展名判断已有压缩包，供解压使用。
func detectArchiveFormat(name string) string {
	lower := strings.ToLower(name)
	switch {
	case strings.HasSuffix(lower, ".zip"):
		return "zip"
	case strings.HasSuffix(lower, ".tar.gz"), strings.HasSuffix(lower, ".tgz"):
		return "tar.gz"
	default:
		return ""
	}
}
