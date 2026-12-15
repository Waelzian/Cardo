package pluginpkg

import (
	"archive/tar"
	"bytes"
	"compress/gzip"
	"crypto/ed25519"
	"crypto/sha256"
	"encoding/base64"
	"encoding/hex"
	"encoding/json"
	"fmt"
	"io"
	"path"
	"sort"
	"strings"
)

type ManifestFile struct {
	Path   string `json:"path"`
	Sha256 string `json:"sha256"`
}

type Signature struct {
	Algorithm string `json:"algorithm"`
	KeyID     string `json:"keyId"`
	PublicKey string `json:"publicKey"`
	Value     string `json:"value"`
}

type Manifest struct {
	Name               string          `json:"name"`
	Version            string          `json:"version"`
	ApisixVersionRange string          `json:"apisixVersionRange"`
	Positions          []string        `json:"positions"`
	EncryptFields      []string        `json:"encryptFields"`
	Schema             json.RawMessage `json:"schema"`
	Files              []ManifestFile  `json:"files"`
	Signature          *Signature      `json:"signature"`
}

type Package struct {
	Manifest Manifest
	Files    map[string][]byte
}

func Read(archive []byte, expectedSha256 string, signature *Signature, requireSignature bool) (*Package, error) {
	sum := sha256.Sum256(archive)
	actual := hex.EncodeToString(sum[:])
	if expectedSha256 != "" && !strings.EqualFold(actual, expectedSha256) {
		return nil, fmt.Errorf("归档 sha256 不匹配")
	}

	gzipReader, err := gzip.NewReader(bytes.NewReader(archive))
	if err != nil {
		return nil, fmt.Errorf("不是合法的 tar.gz: %w", err)
	}
	defer gzipReader.Close()

	files := make(map[string][]byte)
	reader := tar.NewReader(gzipReader)
	total := 0

	for {
		header, err := reader.Next()
		if err == io.EOF {
			break
		}
		if err != nil {
			return nil, fmt.Errorf("读取归档失败: %w", err)
		}
		if header.FileInfo().IsDir() {
			continue
		}
		if header.Typeflag != tar.TypeReg && header.Typeflag != tar.TypeRegA {
			return nil, fmt.Errorf("插件包只能包含普通文件")
		}

		name := path.Clean(strings.ReplaceAll(header.Name, "\\", "/"))
		name = strings.TrimPrefix(name, "./")
		if name == "." || strings.HasPrefix(name, "/") || strings.Contains(name, "..") || strings.Contains(name, ":") {
			return nil, fmt.Errorf("非法路径: %s", header.Name)
		}
		if _, exists := files[name]; exists {
			return nil, fmt.Errorf("重复路径: %s", name)
		}

		data, err := io.ReadAll(io.LimitReader(reader, 20<<20))
		if err != nil {
			return nil, err
		}
		total += len(data)
		if total > 50<<20 {
			return nil, fmt.Errorf("插件包解压后过大")
		}
		files[name] = data
	}

	manifestBytes, ok := files["manifest.json"]
	if !ok {
		return nil, fmt.Errorf("缺少 manifest.json")
	}

	var manifest Manifest
	if err := json.Unmarshal(manifestBytes, &manifest); err != nil {
		return nil, fmt.Errorf("manifest 不是合法 JSON: %w", err)
	}
	delete(files, "manifest.json")

	if err := validateFiles(manifest, files); err != nil {
		return nil, err
	}

	if signature != nil && signature.Value != "" {
		publicKey := signature.PublicKey
		if publicKey == "" {
			return nil, fmt.Errorf("缺少签名公钥")
		}
		if err := verifySignature(manifest, signature.Value, publicKey); err != nil {
			return nil, err
		}
	} else if requireSignature {
		return nil, fmt.Errorf("当前环境要求签名插件包")
	}

	return &Package{Manifest: manifest, Files: files}, nil
}

func validateFiles(manifest Manifest, files map[string][]byte) error {
	allowed := func(name string) bool {
		return name == manifest.Name+".lua" ||
			(strings.HasPrefix(name, "lib/") && strings.HasSuffix(name, ".lua"))
	}

	declared := make(map[string]string, len(manifest.Files))
	for _, file := range manifest.Files {
		declared[file.Path] = file.Sha256
	}
	if len(declared) != len(files) {
		return fmt.Errorf("manifest.files 与实际文件数量不一致")
	}

	for name, data := range files {
		if !allowed(name) {
			return fmt.Errorf("不允许的文件: %s", name)
		}
		expected, ok := declared[name]
		if !ok {
			return fmt.Errorf("manifest.files 缺少 %s", name)
		}
		sum := sha256.Sum256(data)
		if !strings.EqualFold(hex.EncodeToString(sum[:]), expected) {
			return fmt.Errorf("文件 %s 的 sha256 不匹配", name)
		}
	}

	return nil
}

func verifySignature(manifest Manifest, signatureBase64, publicKeyBase64 string) error {
	publicKey, err := base64.StdEncoding.DecodeString(publicKeyBase64)
	if err != nil || len(publicKey) != ed25519.PublicKeySize {
		return fmt.Errorf("签名公钥不合法")
	}
	signature, err := base64.StdEncoding.DecodeString(signatureBase64)
	if err != nil || len(signature) != ed25519.SignatureSize {
		return fmt.Errorf("签名值不合法")
	}

	payload := buildPayload(manifest)
	if !ed25519.Verify(ed25519.PublicKey(publicKey), []byte(payload), signature) {
		return fmt.Errorf("插件包签名无效")
	}
	return nil
}

func buildPayload(manifest Manifest) string {
	files := append([]ManifestFile(nil), manifest.Files...)
	sort.Slice(files, func(i, j int) bool { return files[i].Path < files[j].Path })

	var builder strings.Builder
	builder.WriteString("cardo-plugin-pack-v1\n")
	builder.WriteString("name=" + manifest.Name + "\n")
	builder.WriteString("version=" + manifest.Version + "\n")
	builder.WriteString("apisixVersionRange=" + manifest.ApisixVersionRange + "\n")
	builder.WriteString("files:\n")
	for _, file := range files {
		builder.WriteString(file.Path + "=" + file.Sha256 + "\n")
	}
	return builder.String()
}
