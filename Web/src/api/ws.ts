import { WS_ORIGIN } from './client';

export interface WsEnvelope {
  event: string;
  data: any;
  serverNow?: string;
}

export function wsBaseUrl(): string {
  const base = WS_ORIGIN || (typeof window !== 'undefined' ? window.location.origin : 'http://localhost:8000');
  return base.replace(/^http:/i, 'ws:').replace(/^https:/i, 'wss:');
}

export class LiveWsClient {
  private ws: WebSocket | null = null;
  private closedManually = false;
  private attempt = 0;
  private reconnectTimer: number | null = null;
  private pingTimer: number | null = null;
  public serverOffsetMs = 0;
  public lastRttMs = 0;
  private hasSyncedClock = false;
  private onlineHandler: (() => void) | null = null;
  private visHandler: (() => void) | null = null;

  constructor(
    private roomId: string,
    private token: string,
    private onEvent: (env: WsEnvelope) => void,
    private onStatus: (status: 'connecting' | 'connected' | 'reconnecting' | 'closed') => void,
  ) {}

  connect() {
    this.closedManually = false;
    this.attachBrowserListeners();
    this.openSocket();
  }

  private attachBrowserListeners() {
    if (typeof window === 'undefined') return;
    if (!this.onlineHandler) {
      this.onlineHandler = () => {
        if (!this.closedManually && (!this.ws || this.ws.readyState !== WebSocket.OPEN)) {
          this.attempt = 0;
          if (this.reconnectTimer !== null) {
            clearTimeout(this.reconnectTimer);
            this.reconnectTimer = null;
          }
          this.openSocket();
        }
      };
      window.addEventListener('online', this.onlineHandler);
    }
    if (!this.visHandler) {
      this.visHandler = () => {
        if (document.visibilityState === 'visible' && !this.closedManually) {
          if (!this.ws || this.ws.readyState !== WebSocket.OPEN) {
            this.attempt = 0;
            if (this.reconnectTimer !== null) {
              clearTimeout(this.reconnectTimer);
              this.reconnectTimer = null;
            }
            this.openSocket();
          } else {
            // Ping ngay khi quay lại tab để đồng bộ lại đồng hồ server
            this.sendPing();
          }
        }
      };
      document.addEventListener('visibilitychange', this.visHandler);
    }
  }

  private detachBrowserListeners() {
    if (typeof window === 'undefined') return;
    if (this.onlineHandler) {
      window.removeEventListener('online', this.onlineHandler);
      this.onlineHandler = null;
    }
    if (this.visHandler) {
      document.removeEventListener('visibilitychange', this.visHandler);
      this.visHandler = null;
    }
  }

  private sendPing() {
    if (this.ws && this.ws.readyState === WebSocket.OPEN) {
      this.ws.send(JSON.stringify({ type: 'ping', ts: Date.now() }));
    }
  }

  private openSocket() {
    if (this.ws && (this.ws.readyState === WebSocket.OPEN || this.ws.readyState === WebSocket.CONNECTING)) {
      return;
    }
    this.onStatus(this.attempt === 0 ? 'connecting' : 'reconnecting');
    const url = `${wsBaseUrl()}/ws/live/${encodeURIComponent(this.roomId)}?token=${encodeURIComponent(this.token)}`;
    const ws = new WebSocket(url);
    this.ws = ws;

    ws.onopen = () => {
      this.attempt = 0;
      this.onStatus('connected');
      this.sendPing(); // Đo RTT & đồng bộ đồng hồ ngay lập tức
      this.startPing();
    };

    ws.onmessage = (ev) => {
      try {
        const msg: WsEnvelope & { clientTs?: number } = JSON.parse(ev.data);
        if (msg.event === 'pong' && msg.serverNow && typeof msg.clientTs === 'number') {
          const now = Date.now();
          const rtt = Math.max(0, now - msg.clientTs);
          this.lastRttMs = rtt;
          const sampleOffset = Date.parse(msg.serverNow) + rtt / 2 - now;
          this.serverOffsetMs = this.hasSyncedClock
            ? Math.round(this.serverOffsetMs * 0.7 + sampleOffset * 0.3)
            : Math.round(sampleOffset);
          this.hasSyncedClock = true;
          return;
        }
        if (msg.serverNow && !this.hasSyncedClock) {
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
      // Jitter nhẹ để tránh cả lớp reconnect cùng một mili-giây
      const baseDelay = Math.min(8000, 800 * Math.pow(2, this.attempt));
      const jitter = Math.round(Math.random() * 400);
      this.attempt += 1;
      this.onStatus('reconnecting');
      this.reconnectTimer = window.setTimeout(() => this.openSocket(), baseDelay + jitter);
    };

    ws.onerror = () => {
      ws.close();
    };
  }

  private startPing() {
    this.stopPing();
    this.pingTimer = window.setInterval(() => this.sendPing(), 10000);
  }

  private stopPing() {
    if (this.pingTimer !== null) {
      clearInterval(this.pingTimer);
      this.pingTimer = null;
    }
  }

  close() {
    this.closedManually = true;
    this.detachBrowserListeners();
    this.stopPing();
    if (this.reconnectTimer !== null) {
      clearTimeout(this.reconnectTimer);
      this.reconnectTimer = null;
    }
    this.ws?.close();
    this.ws = null;
  }
}
