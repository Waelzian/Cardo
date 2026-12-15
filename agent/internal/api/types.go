package api

import "encoding/json"

type EnrollRequest struct {
	Token           string          `json:"token"`
	Name            string          `json:"name"`
	AgentVersion    string          `json:"agentVersion"`
	OS              string          `json:"os"`
	Arch            string          `json:"arch"`
	CsrPem          string          `json:"csrPem"`
	InstanceID      string          `json:"instanceId,omitempty"`
	RuntimeKind     string          `json:"runtimeKind,omitempty"`
	RuntimeManifest json.RawMessage `json:"runtimeManifest,omitempty"`
}

type EnrollResponse struct {
	AgentID              string `json:"agentId"`
	DeploymentID         string `json:"deploymentId"`
	InstanceID           string `json:"instanceId,omitempty"`
	CertificatePem       string `json:"certificatePem"`
	CaPem                string `json:"caPem"`
	HeartbeatSeconds     int    `json:"heartbeatSeconds"`
	StreamPortRangeStart int    `json:"streamPortRangeStart,omitempty"`
	StreamPortRangeEnd   int    `json:"streamPortRangeEnd,omitempty"`
	RuntimeKind          string `json:"runtimeKind,omitempty"`
}

type RenewRequest struct {
	CsrPem string `json:"csrPem"`
}

type RenewResponse struct {
	CertificatePem string `json:"certificatePem"`
	ExpiresAt      string `json:"expiresAt"`
}

type ServerEnrollRequest struct {
	Token        string `json:"token"`
	Name         string `json:"name"`
	AgentVersion string `json:"agentVersion"`
	OS           string `json:"os"`
	Arch         string `json:"arch"`
	CsrPem       string `json:"csrPem"`
}

type ServerEnrollResponse struct {
	ServerID       string `json:"serverId"`
	CertificatePem string `json:"certificatePem"`
	CaPem          string `json:"caPem"`
	ExpiresAt      string `json:"expiresAt"`
}

type HeartbeatRequest struct {
	AgentVersion   string          `json:"agentVersion"`
	OS             string          `json:"os"`
	Arch           string          `json:"arch"`
	Capabilities   json.RawMessage `json:"capabilities"`
	ManagedPlugins json.RawMessage `json:"managedPlugins"`
	StreamProxy    json.RawMessage `json:"streamProxy"`
	ConfigHash     string          `json:"configHash"`
	LastError      string          `json:"lastError"`
}

type HeartbeatResponse struct {
	ServerTime            string `json:"serverTime"`
	PendingCommands       int    `json:"pendingCommands"`
	DesiredStreamRevision *int   `json:"desiredStreamRevision"`
}

type ClaimRequest struct {
	WaitSeconds int `json:"waitSeconds"`
}

type CommandEnvelope struct {
	ID       string          `json:"id"`
	Kind     string          `json:"kind"`
	IssuedAt string          `json:"issuedAt"`
	Deadline string          `json:"deadline"`
	Payload  json.RawMessage `json:"payload"`
}

type Step struct {
	Stage  string          `json:"stage"`
	Status string          `json:"status"`
	Detail json.RawMessage `json:"detail,omitempty"`
	Error  string          `json:"error,omitempty"`
}

type CommandResult struct {
	Status    string `json:"status"`
	Result    any    `json:"result,omitempty"`
	Error     string `json:"error,omitempty"`
	ErrorCode string `json:"errorCode,omitempty"`
}

type InstallPayload struct {
	PluginName         string     `json:"pluginName"`
	Version            string     `json:"version"`
	VersionID          string     `json:"versionId"`
	PackID             string     `json:"packId"`
	Sha256             string     `json:"sha256"`
	Positions          []string   `json:"positions"`
	Signature          *Signature `json:"signature"`
	ArchiveURL         string     `json:"archiveUrl"`
	KnownHTTPPlugins   []string   `json:"knownHttpPlugins"`
	KnownStreamPlugins []string   `json:"knownStreamPlugins"`
}

type Signature struct {
	KeyID     string `json:"keyId"`
	PublicKey string `json:"publicKey"`
	Value     string `json:"value"`
}

type Listener struct {
	Protocol       string `json:"protocol"`
	Port           int    `json:"port"`
	Tls            bool   `json:"tls"`
	TlsPassthrough bool   `json:"tlsPassthrough"`
}

type StreamProfilePayload struct {
	Action    string     `json:"action"`
	Revision  int        `json:"revision"`
	Listeners []Listener `json:"listeners"`
}
