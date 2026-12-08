import { API_BASE } from './client';

export interface WsEnvelope {
  event: string;
  data: any;
  serverNow?: string;
}

export function wsBaseUrl(): string {
  return API_BASE.replace(/^http:/i, 'ws:').replace(/^https:/i, 'wss:');
}

export class LiveWsClient {
  private ws: WebSocket | null = null;
  private closedManually = false;
  private attempt = 0;
  private reconnectTimer: number | null = null;
  private pingTimer: number | null = null;
  public serverOffsetMs = 0;

  constructor(
    private roomId: string,
    private token: string,
    private onEvent: (env: WsEnvelope) => void,
    private onStatus: (status: 'connecting' | 'connected' | 'reconnecting' | 'closed') => void,
  ) {}

  connect() {
    this.closedManually = false;
    this.openSocket();
  }

  private openSocket() {
    this.onStatus(this.attempt === 0 ? 'connecting' : 'reconnecting');
    const url = `${wsBaseUrl()}/ws/live/${encodeURIComponent(this.roomId)}?token=${encodeURIComponent(this.token)}`;
    const ws = new WebSocket(url);
    this.ws = ws;

    ws.onopen = () => {
      this.attempt = 0;
      this.onStatus('connected');
      this.startPing();
    };

    ws.onmessage = (ev) => {
      try {
        const msg: WsEnvelope = JSON.parse(ev.data);
        if (msg.serverNow) {
          this.serverOffsetMs = Date.parse(msg.serverNow) - Date.now();
        }
        this.onEvent(msg);
      } catch {
        // ignore malformed frames
      }
    };

    ws.onclose = () => {
      this.stopPing();
      if (this.closedManually) {
        this.onStatus('closed');
        return;
      }
      const delay = Math.min(8000, 1000 * Math.pow(2, this.attempt));
      this.attempt += 1;
      this.onStatus('reconnecting');
      this.reconnectTimer = window.setTimeout(() => this.openSocket(), delay);
    };

    ws.onerror = () => {
      ws.close();
    };
  }

  private startPing() {
    this.stopPing();
    this.pingTimer = window.setInterval(() => {
      if (this.ws && this.ws.readyState === WebSocket.OPEN) {
        this.ws.send(JSON.stringify({ type: 'ping', ts: Date.now() }));
      }
    }, 10000);
  }

  private stopPing() {
    if (this.pingTimer !== null) {
      clearInterval(this.pingTimer);
      this.pingTimer = null;
    }
  }

  close() {
    this.closedManually = true;
    this.stopPing();
    if (this.reconnectTimer !== null) {
      clearTimeout(this.reconnectTimer);
      this.reconnectTimer = null;
    }
    this.ws?.close();
    this.ws = null;
  }
}
