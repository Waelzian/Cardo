package serveragent

import (
	"context"
	"encoding/json"
	"errors"
	"io"
	"strconv"
	"strings"
	"time"

	agentv1 "cardo-agent/internal/proto/agentv1"
)

const (
	processListTimeout = 15 * time.Second
	serviceDetailLimit = 10 * time.Second
	cronOperationLimit = 10 * time.Second
	logFollowChunkSize = 32 * 1024
)

func (s *controlSession) handleProcessList(request *agentv1.ProcessListRequest) {
	result := &agentv1.ProcessListResult{
		RequestId:       request.RequestId,
		CollectedAtUnix: time.Now().Unix(),
	}

	ctx, cancel := context.WithTimeout(s.ctx, processListTimeout)
	defer cancel()

	processes, ports, truncated, err := listHostProcesses(ctx, int(request.Limit), request.Sort)
	if err != nil {
		result.Error = err.Error()
		result.ErrorCode = agentErrorCode(err)
		s.enqueueProcessList(result)
		return
	}

	for _, item := range processes {
		result.Processes = append(result.Processes, &agentv1.ProcessInfo{
			Pid:         item.PID,
			Ppid:        item.ParentPID,
			Name:        item.Name,
			User:        item.User,
			CpuPercent:  item.CPUPercent,
			MemoryBytes: item.MemoryBytes,
			Command:     item.Command,
			State:       item.State,
		})
	}

	for _, item := range ports {
		result.Ports = append(result.Ports, &agentv1.ListenPortInfo{
			Protocol:     item.Protocol,
			LocalAddress: item.Address,
			Port:         item.Port,
			State:        item.State,
			Pid:          item.PID,
			ProcessName:  item.ProcessName,
		})
	}

	result.Truncated = truncated
	s.enqueueProcessList(result)
}

func (s *controlSession) enqueueProcessList(result *agentv1.ProcessListResult) {
	s.enqueue(&agentv1.AgentMessage{
		Payload: &agentv1.AgentMessage_ProcessListResult{ProcessListResult: result},
	})
}

func (s *controlSession) handleServiceDetail(request *agentv1.ServiceDetailRequest) {
	result := &agentv1.ServiceDetailResult{RequestId: request.RequestId, Name: request.Unit}

	ctx, cancel := context.WithTimeout(s.ctx, serviceDetailLimit)
	defer cancel()

	detail, err := serviceDetail(ctx, request.Unit)
	if err != nil {
		result.Error = err.Error()
		result.ErrorCode = agentErrorCode(err)
		if strings.Contains(err.Error(), "not_supported") {
			result.ErrorCode = "not_supported"
		}
		s.enqueueServiceDetail(result)
		return
	}

	result.Name = detail.Name
	result.Description = detail.Description
	result.ActiveState = detail.ActiveState
	result.SubState = detail.SubState
	result.UnitFileState = detail.UnitFileState
	result.MainPid = detail.MainPID
	result.MemoryCurrent = detail.MemoryBytes
	result.FragmentPath = detail.Fragment
	s.enqueueServiceDetail(result)
}

func (s *controlSession) enqueueServiceDetail(result *agentv1.ServiceDetailResult) {
	s.enqueue(&agentv1.AgentMessage{
		Payload: &agentv1.AgentMessage_ServiceDetailResult{ServiceDetailResult: result},
	})
}

func (s *controlSession) handleCronList(request *agentv1.CronListRequest) {
	result := &agentv1.CronListResult{RequestId: request.RequestId}

	ctx, cancel := context.WithTimeout(s.ctx, cronOperationLimit)
	defer cancel()

	entries, err := listCronEntries(ctx)
	if err != nil {
		result.Error = err.Error()
		result.ErrorCode = cronErrorCode(err)
		s.enqueueCronList(result)
		return
	}

	for _, entry := range entries {
		result.Entries = append(result.Entries, toCronEntryMessage(entry))
	}

	s.enqueueCronList(result)
}

func (s *controlSession) enqueueCronList(result *agentv1.CronListResult) {
	s.enqueue(&agentv1.AgentMessage{
		Payload: &agentv1.AgentMessage_CronListResult{CronListResult: result},
	})
}

func (s *controlSession) handleCronSave(request *agentv1.CronSaveRequest) {
	result := &agentv1.CronSaveResult{RequestId: request.RequestId}

	if s.state.isReadOnly() {
		result.Error = "服务器处于只读模式，禁止修改定时任务"
		result.ErrorCode = "read_only"
		s.enqueueCronSave(result)
		return
	}

	ctx, cancel := context.WithTimeout(s.ctx, cronOperationLimit)
	defer cancel()

	entry, err := saveCronEntry(ctx, cronEntry{
		ID:       request.Id,
		Name:     request.Name,
		Schedule: request.Schedule,
		Command:  request.Command,
		Enabled:  request.Enabled,
	})

	if err != nil {
		result.Error = err.Error()
		result.ErrorCode = cronErrorCode(err)
		s.enqueueCronSave(result)
		return
	}

	result.Entry = toCronEntryMessage(*entry)
	s.enqueueCronSave(result)
}

func (s *controlSession) enqueueCronSave(result *agentv1.CronSaveResult) {
	s.enqueue(&agentv1.AgentMessage{
		Payload: &agentv1.AgentMessage_CronSaveResult{CronSaveResult: result},
	})
}

func (s *controlSession) handleCronDelete(request *agentv1.CronDeleteRequest) {
	result := &agentv1.CronDeleteResult{RequestId: request.RequestId}

	if s.state.isReadOnly() {
		result.Error = "服务器处于只读模式，禁止修改定时任务"
		result.ErrorCode = "read_only"
		s.enqueueCronDelete(result)
		return
	}

	if err := deleteCronEntry(s.ctx, request.Id); err != nil {
		result.Error = err.Error()
		result.ErrorCode = cronErrorCode(err)
		s.enqueueCronDelete(result)
		return
	}

	result.Success = true
	s.enqueueCronDelete(result)
}

func (s *controlSession) enqueueCronDelete(result *agentv1.CronDeleteResult) {
	s.enqueue(&agentv1.AgentMessage{
		Payload: &agentv1.AgentMessage_CronDeleteResult{CronDeleteResult: result},
	})
}

func cronErrorCode(err error) string {
	var coded *agentError
	if errors.As(err, &coded) && coded.code != "" {
		return coded.code
	}

	if strings.Contains(err.Error(), "not_supported") {
		return "not_supported"
	}

	return agentErrorCode(err)
}

func toCronEntryMessage(entry cronEntry) *agentv1.CronEntry {
	return &agentv1.CronEntry{
		Id:       entry.ID,
		Name:     entry.Name,
		Schedule: entry.Schedule,
		Command:  entry.Command,
		User:     entry.User,
		Enabled:  entry.Enabled,
		File:     entry.File,
	}
}

// sendLogFollow 把跟随型日志源持续写入 bulk 流，直到对端取消或进程退出。
func (s *controlSession) sendLogFollow(ctx context.Context, request *agentv1.OpenLogStream) {
	bulk := s.currentBulk()
	if bulk == nil {
		s.reportAgentError(request.RequestId, "bulk_unavailable", "数据通道尚未就绪")
		return
	}

	requestID := request.RequestId

	if request.Source == "file" && !s.state.filesAllowed() {
		bulk.writeError(requestID, bulkStreamLogFollow, "files_disabled", "服务器未开启文件管理能力")
		return
	}

	var reader io.ReadCloser
	var err error
	if request.Source == "container" {
		reader, err = s.runner.openContainerLogs(ctx, request.Target, int(request.TailLines), request.Follow)
	} else {
		reader, err = startLogFollow(ctx, request.Source, request.Target, int(request.TailLines))
	}
	if err != nil {
		bulk.writeError(requestID, bulkStreamLogFollow, agentErrorCode(err), err.Error())
		return
	}
	defer reader.Close()

	buffer := make([]byte, logFollowChunkSize)
	var total uint64

	for {
		read, readErr := reader.Read(buffer)
		if read > 0 {
			total += uint64(read)

			if err := bulk.writeData(ctx, requestID, bulkStreamLogFollow, buffer[:read], 0); err != nil {
				// 面板关闭或信用超时：退出循环，由 defer 终止子进程。
				return
			}
		}

		if readErr != nil {
			if readErr == io.EOF {
				_ = bulk.writeEnd(requestID, bulkStreamLogFollow, "", total)
				return
			}

			if ctx.Err() == nil {
				bulk.writeError(requestID, bulkStreamLogFollow, "internal", readErr.Error())
			}
			return
		}
	}
}

// signalFromParams 解析 process.signal 的动作参数。
func signalFromParams(paramsJSON string) (string, error) {
	if strings.TrimSpace(paramsJSON) == "" {
		return "SIGTERM", nil
	}

	var payload struct {
		Signal string `json:"signal"`
	}

	if err := json.Unmarshal([]byte(paramsJSON), &payload); err != nil {
		return "", &agentError{code: "invalid_request", message: "动作参数不是合法 JSON"}
	}

	signal := strings.ToUpper(strings.TrimSpace(payload.Signal))
	if signal == "" {
		signal = "SIGTERM"
	}

	return signal, nil
}

func signalTarget(target string) (int32, error) {
	pid, err := strconv.ParseInt(strings.TrimSpace(target), 10, 32)
	if err != nil || pid <= 0 {
		return 0, &agentError{code: "invalid_request", message: "进程信号的目标必须是正整数 PID"}
	}

	return int32(pid), nil
}
