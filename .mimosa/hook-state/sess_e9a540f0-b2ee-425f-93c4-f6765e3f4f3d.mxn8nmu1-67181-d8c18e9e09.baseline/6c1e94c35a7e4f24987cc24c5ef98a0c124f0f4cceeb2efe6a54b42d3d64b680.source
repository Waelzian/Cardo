package serveragent

import (
	"crypto/ecdsa"
	"crypto/sha256"
	"crypto/x509"
	"encoding/base64"
	"encoding/hex"
	"encoding/json"
	"fmt"
	"io"
	"net/http"
	"os"
	"os/exec"
	"path/filepath"
	"runtime"
	"strconv"
	"strings"
	"time"

	agentv1 "cardo-agent/internal/proto/agentv1"
)

const updateDownloadLimit = 200 * 1024 * 1024

// releaseManifest 与控制面 AgentReleaseManifest.Build 的字段必须完全一致。
type releaseManifest struct {
	Version  string `json:"version"`
	Platform string `json:"platform"`
	Arch     string `json:"arch"`
	Sha256   string `json:"sha256"`
	Size     int64  `json:"size"`
}

// verifyUpdateManifest 先验签，再把清单与消息字段逐项比对；
// 只验签不比对会让签名失去约束力（消息里的哈希/下载地址可被替换）。
func verifyUpdateManifest(update *agentv1.AgentUpdate, key *ecdsa.PublicKey) error {
	signature, err := base64.StdEncoding.DecodeString(update.Signature)
	if err != nil {
		return fmt.Errorf("更新签名格式不合法")
	}

	digest := sha256.Sum256([]byte(update.Manifest))
	if !ecdsa.VerifyASN1(key, digest[:], signature) {
		return fmt.Errorf("更新清单签名校验失败")
	}

	var manifest releaseManifest
	if err := json.Unmarshal([]byte(update.Manifest), &manifest); err != nil {
		return fmt.Errorf("更新清单格式不合法")
	}

	if manifest.Version != update.Version ||
		!strings.EqualFold(manifest.Platform, update.Platform) ||
		!strings.EqualFold(manifest.Arch, update.Arch) ||
		!strings.EqualFold(manifest.Sha256, update.Sha256) {
		return fmt.Errorf("更新清单与消息不一致")
	}

	if manifest.Size > 0 && update.Size > 0 && manifest.Size != update.Size {
		return fmt.Errorf("更新清单大小与消息不一致")
	}

	return nil
}

// cleanupUpdateArtifacts 清理上一次更新遗留的临时文件；进程能运行到这里说明当前二进制可用，
// 因此上一轮的 .bak 已无保留价值。
func cleanupUpdateArtifacts() {
	exe, err := os.Executable()
	if err != nil {
		return
	}

	exe, _ = filepath.Abs(exe)
	_ = os.Remove(exe + ".new")

	// .bak 可能正被 update-watch 用作回滚源；只清理明显陈旧的备份。
	if info, err := os.Stat(exe + ".bak"); err == nil {
		if time.Since(info.ModTime()) > 10*time.Minute {
			_ = os.Remove(exe + ".bak")
		} else {
			// 非服务方式运行时没有 watchdog：稍后再清理本次遗留的备份。
			backup := exe + ".bak"
			time.AfterFunc(15*time.Minute, func() {
				if current, err := os.Stat(backup); err == nil && time.Since(current.ModTime()) > 10*time.Minute {
					_ = os.Remove(backup)
				}
			})
		}
	}

	patterns := []string{
		filepath.Join(filepath.Dir(exe), ".cardo-agent-updater-*"),
		filepath.Join(os.TempDir(), "cardo-agent-updater-*"),
	}

	for _, pattern := range patterns {
		matches, err := filepath.Glob(pattern)
		if err != nil {
			continue
		}

		for _, path := range matches {
			_ = os.Remove(path)
		}
	}
}

// handleAgentUpdate 校验签名与哈希后把新二进制写到目标旁，再交给独立 helper 替换并重启。
func (s *controlSession) handleAgentUpdate(update *agentv1.AgentUpdate) {
	if !s.state.beginUpdate() {
		return
	}

	result := &agentv1.AgentUpdateResult{ReleaseId: update.ReleaseId}
	fail := func(code, message string) {
		result.Success = false
		result.Error = message
		result.ErrorCode = code
		s.enqueue(&agentv1.AgentMessage{
			Payload: &agentv1.AgentMessage_AgentUpdateResult{AgentUpdateResult: result},
		})
		s.state.finishUpdate()
	}

	if update.Version == "" || update.Sha256 == "" || update.DownloadUrl == "" ||
		update.DownloadToken == "" || update.Manifest == "" {
		fail("invalid_request", "更新消息缺少版本、哈希、地址、令牌或清单")
		return
	}

	if !strings.EqualFold(update.Platform, runtime.GOOS) || !strings.EqualFold(update.Arch, runtime.GOARCH) {
		fail("platform_mismatch", "更新包与当前平台不匹配")
		return
	}

	publicKey := s.state.publicKey()
	if publicKey == "" {
		fail("update_key_missing", "面板未下发更新公钥")
		return
	}

	keyBytes, err := base64.StdEncoding.DecodeString(publicKey)
	if err != nil {
		fail("update_key_invalid", "更新公钥格式不合法")
		return
	}

	parsed, err := x509.ParsePKIXPublicKey(keyBytes)
	if err != nil {
		fail("update_key_invalid", "更新公钥解析失败")
		return
	}

	ecdsaKey, ok := parsed.(*ecdsa.PublicKey)
	if !ok {
		fail("update_key_invalid", "更新公钥类型不匹配")
		return
	}

	if err := verifyUpdateManifest(update, ecdsaKey); err != nil {
		fail("signature_invalid", err.Error())
		return
	}

	exe, err := os.Executable()
	if err != nil {
		fail("update_failed", "无法定位当前二进制")
		return
	}

	exe, _ = filepath.Abs(exe)
	newPath := exe + ".new"
	if err := downloadUpdate(update.DownloadUrl, update.DownloadToken, newPath, update.Sha256, update.Size); err != nil {
		_ = os.Remove(newPath)
		fail("download_failed", err.Error())
		return
	}

	if err := os.Chmod(newPath, 0o755); err != nil && runtime.GOOS != "windows" {
		_ = os.Remove(newPath)
		fail("update_failed", err.Error())
		return
	}

	if runtime.GOOS != "windows" {
		if err := replaceInPlace(exe, newPath); err != nil {
			_ = os.Remove(newPath)
			fail("update_failed", err.Error())
			return
		}

		// 由旧进程拉起独立观察者：exec 后若新版本未保持运行，恢复 .bak 并重启。
		startUpdateWatchdog(exe)

		result.Success = true
		s.enqueue(&agentv1.AgentMessage{
			Payload: &agentv1.AgentMessage_AgentUpdateResult{AgentUpdateResult: result},
		})
		time.Sleep(500 * time.Millisecond)

		if err := execSelf(exe); err != nil {
			restoreBackup(exe)
			fail("update_failed", "新版本启动失败，已回滚")
			return
		}

		return
	}

	helper, err := stageUpdater(exe)
	if err != nil {
		_ = os.Remove(newPath)
		fail("update_failed", err.Error())
		return
	}

	command := exec.Command(
		helper,
		"update-apply",
		"--target", exe,
		"--source", newPath,
		"--pid", strconv.Itoa(os.Getpid()),
		"--service", updateServiceName(),
		"--data-dir", s.dataDir,
	)
	command.Stdout = os.Stdout
	command.Stderr = os.Stderr
	detach(command)

	if err := command.Start(); err != nil {
		_ = os.Remove(newPath)
		_ = os.Remove(helper)
		fail("update_failed", "启动更新助手失败")
		return
	}

	result.Success = true
	s.enqueue(&agentv1.AgentMessage{
		Payload: &agentv1.AgentMessage_AgentUpdateResult{AgentUpdateResult: result},
	})

	// 给控制流留出送达时间；助手会等待本进程退出后替换并重启。
	time.Sleep(800 * time.Millisecond)
	os.Exit(0)
}

func downloadUpdate(url, token, target, expectedSha string, expectedSize int64) error {
	client := &http.Client{Timeout: 5 * time.Minute}

	request, err := http.NewRequest(http.MethodGet, url, nil)
	if err != nil {
		return fmt.Errorf("更新下载地址不合法: %w", err)
	}

	// 新协议把令牌放在请求头，避免完整下载地址进入反向代理访问日志。
	if token != "" {
		request.Header.Set("Authorization", "Bearer "+token)
	}

	response, err := client.Do(request)
	if err != nil {
		return fmt.Errorf("下载更新包失败: %w", err)
	}
	defer response.Body.Close()

	if response.StatusCode != http.StatusOK {
		return fmt.Errorf("下载更新包返回 HTTP %d", response.StatusCode)
	}

	file, err := os.Create(target)
	if err != nil {
		return err
	}
	defer file.Close()

	hasher := sha256.New()
	written, err := io.Copy(io.MultiWriter(file, hasher), io.LimitReader(response.Body, updateDownloadLimit+1))
	if err != nil {
		return fmt.Errorf("写入更新包失败: %w", err)
	}

	if written > updateDownloadLimit {
		return fmt.Errorf("更新包超过 %d 字节", updateDownloadLimit)
	}

	if expectedSize > 0 && written != expectedSize {
		return fmt.Errorf("更新包长度不一致")
	}

	actual := hex.EncodeToString(hasher.Sum(nil))
	if !strings.EqualFold(actual, expectedSha) {
		return fmt.Errorf("更新包 SHA-256 校验失败")
	}

	return nil
}

// startUpdateWatchdog 仅在以 systemd 服务运行时启用：exec 之后由独立进程确认新版本保持运行，
// 否则恢复 .bak；手工前台运行的代理没有服务名，保持原有的 exec 失败回滚。
func startUpdateWatchdog(exe string) {
	service := updateServiceName()
	if !serviceActive(service) {
		return
	}

	helper, err := stageUpdater(exe)
	if err != nil {
		return
	}

	expect, err := fileSha256(exe + ".bak")
	if err != nil {
		_ = os.Remove(helper)
		return
	}

	command := exec.Command(
		helper,
		"update-watch",
		"--target", exe,
		"--backup", exe+".bak",
		"--service", service,
		"--expect", expect,
		"--wait", "30s",
	)
	command.Stdout = os.Stdout
	command.Stderr = os.Stderr
	detach(command)

	if err := command.Start(); err != nil {
		_ = os.Remove(helper)
	}
}

func stageUpdater(exe string) (string, error) {
	extension := ""
	if runtime.GOOS == "windows" {
		extension = ".exe"
	}

	// 放在目标二进制同目录：安装目录通常只有服务账号可写，避免 /tmp 上被替换。
	helper := filepath.Join(
		filepath.Dir(exe),
		fmt.Sprintf(".cardo-agent-updater-%d%s", time.Now().UnixNano(), extension))
	source, err := os.Open(exe)
	if err != nil {
		return "", err
	}
	defer source.Close()

	target, err := os.Create(helper)
	if err != nil {
		return "", err
	}

	if _, err := io.Copy(target, source); err != nil {
		_ = target.Close()
		_ = os.Remove(helper)
		return "", err
	}

	_ = target.Close()
	_ = os.Chmod(helper, 0o755)
	return helper, nil
}

func updateServiceName() string {
	if runtime.GOOS == "windows" {
		return "CardoAgent"
	}
	return "cardo-agent"
}
