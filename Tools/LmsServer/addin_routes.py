"""Phát gói cài add-in cho học viên ngay trên LMS.

Gói GỐC (ExcelPractice-Student-base.zip, build một lần trên Windows) được lưu trong storage của LMS (S3/R2 hoặc đĩa).
Mỗi lần học viên bấm "Tải add-in", máy chủ gắn địa chỉ máy chủ ĐÚNG của chính nó vào gói rồi trả về:
không ai phải build lại, gửi file riêng, hay sửa địa chỉ bằng tay.

Nguồn gói gốc (ưu tiên từ trên xuống):
  1. Giáo viên/admin tải lên trong trang "Tải add-in" của LMS (POST /api/addin/upload).
  2. Bản mới nhất trong GitHub Release do GitHub Actions build (đặt ADDIN_GITHUB_REPO, tuỳ chọn GITHUB_TOKEN nếu repo riêng tư).
"""
from __future__ import annotations

import asyncio
import hashlib
import io
import json
import logging
import os
import time
import zipfile
from datetime import datetime, timezone
from pathlib import Path
from typing import Any

import httpx
from fastapi import APIRouter, Depends, File, HTTPException, Request, UploadFile
from fastapi.responses import Response

from auth import require_teacher
from storage import get_storage

log = logging.getLogger("addin")
router = APIRouter()

BASE_KEY = "addin/MosPractice-Student-base.zip"
LEGACY_BASE_KEY = "addin/ExcelPractice-Student-base.zip"
META_KEY = "addin/meta.json"
ASSET_NAME = "MosPractice-Student-base.zip"
LEGACY_ASSET_NAME = "ExcelPractice-Student-base.zip"
MAX_BYTES = 120 * 1024 * 1024
SYNC_INTERVAL_SEC = 600

_state: dict[str, Any] = {"last_sync_try": 0.0, "last_sync_error": "", "personalized": {}}


def _storage():
    return get_storage(Path(os.environ.get("LMS_DATA", "data")))


def _active_base_key(st) -> str | None:
    if st.exists(BASE_KEY):
        return BASE_KEY
    if st.exists(LEGACY_BASE_KEY):
        return LEGACY_BASE_KEY
    return None


def _read_meta() -> dict[str, Any] | None:
    st = _storage()
    try:
        if st.exists(META_KEY) and _active_base_key(st):
            return json.loads(st.get_bytes(META_KEY).decode("utf-8"))
    except Exception:
        log.exception("Không đọc được meta add-in")
    return None


def public_server_url(request: Request) -> str:
    """Địa chỉ mà học viên dùng để gọi API. PUBLIC_API_URL ghi đè; mặc định lấy từ chính yêu cầu (Render gửi X-Forwarded-*)."""
    env = (os.environ.get("PUBLIC_API_URL") or "").strip().rstrip("/")
    if env:
        return env
    proto = (request.headers.get("x-forwarded-proto") or request.url.scheme or "https").split(",")[0].strip()
    host = (request.headers.get("x-forwarded-host") or request.headers.get("host") or request.url.netloc).split(",")[0].strip()
    return f"{proto}://{host}"


def _norm(name: str) -> str:
    # Compress-Archive của Windows PowerShell 5.1 ghi đường dẫn bằng "\" nên chuẩn hoá khi so sánh
    return name.replace("\\", "/")


def validate_base_zip(raw: bytes) -> dict[str, Any]:
    if len(raw) > MAX_BYTES:
        raise HTTPException(413, "File quá lớn")
    try:
        z = zipfile.ZipFile(io.BytesIO(raw))
        bad = z.testzip()
    except zipfile.BadZipFile:
        raise HTTPException(400, "Không phải file .zip hợp lệ")
    if bad:
        raise HTTPException(400, f"File zip bị hỏng ({bad})")
    names = [_norm(n) for n in z.namelist()]
    if "Install.cmd" not in names:
        raise HTTPException(400, "Gói cài không hợp lệ: thiếu Install.cmd ở thư mục gốc của file zip")
    if not any(n.lower().startswith("app/") and n.lower().endswith(".xll") for n in names):
        raise HTTPException(400, "Gói cài không hợp lệ: thiếu file .xll trong thư mục app/")
    version = ""
    for n in z.namelist():
        if _norm(n) == "version.txt":
            version = z.read(n).decode("utf-8-sig", "ignore").strip()[:60]
    return {"version": version or "không rõ", "fileCount": len(names)}


def personalize(base: bytes, server_url: str, base_sha: str, version: str) -> bytes:
    """Chép gói gốc và gắn lms-server.txt (cả thư mục gốc lẫn app/) + file thông tin minh bạch."""
    zin = zipfile.ZipFile(io.BytesIO(base))
    backslash = any("\\" in n for n in zin.namelist())
    sep = "\\" if backslash else "/"
    out = io.BytesIO()
    with zipfile.ZipFile(out, "w", zipfile.ZIP_DEFLATED) as zout:
        for info in zin.infolist():
            if _norm(info.filename) in ("lms-server.txt", "app/lms-server.txt", "THONG-TIN-GOI-CAI.txt"):
                continue
            zout.writestr(info, zin.read(info.filename), compress_type=zipfile.ZIP_DEFLATED)
        zout.writestr("lms-server.txt", server_url + "\r\n")
        zout.writestr(f"app{sep}lms-server.txt", server_url + "\r\n")
        zout.writestr(
            "THONG-TIN-GOI-CAI.txt",
            "Goi cai dat MosPractice - Excel Add-in (tai tu LMS)\r\n"
            f"Phien ban goc : {version}\r\n"
            f"SHA-256 goi goc: {base_sha}\r\n"
            f"May chu LMS   : {server_url}\r\n"
            f"Tao luc       : {datetime.now(timezone.utc).isoformat()}\r\n\r\n"
            "Goi nay chi cai cho NGUOI DUNG HIEN TAI (khong can quyen quan tri), chi ghi vao HKEY_CURRENT_USER:\r\n"
            "- Tu chuyen du lieu tu ExcelPractice cu (neu co) sang %LOCALAPPDATA%\\MosPractice\r\n"
            "- Chep add-in vao %LOCALAPPDATA%\\MosPractice\\App va dang ky MosPractice.xll cho Excel\r\n"
            "- Them RIENG thu muc add-in vao Trusted Locations cua Excel va go dau 'tai tu Internet'\r\n"
            "- Dang ky duoi .mospractice/.expractice va lien ket mospractice:// (tuong thich nguoc excelpractice://)\r\n"
            "- Tao thu muc Inbox; ghi dia chi may chu o tren vao lms-server.txt\r\n"
            "Khong cai dich vu nen, khong tu chay cung Windows.\r\n"
            "Go cai dat: chay Uninstall-MosPractice.ps1 trong cung thu muc.\r\n"
            "Xem ma nguon cac tap lenh cai dat: mo Install-MosPractice.ps1 bang Notepad.\r\n",
        )
    return out.getvalue()


def _store_base(raw: bytes, source: str, extra: dict[str, Any] | None = None) -> dict[str, Any]:
    check = validate_base_zip(raw)
    meta = {
        "version": check["version"],
        "size": len(raw),
        "sha256": hashlib.sha256(raw).hexdigest(),
        "updatedAt": datetime.now(timezone.utc).isoformat(),
        "source": source,
        **(extra or {}),
    }
    st = _storage()
    st.put_bytes(BASE_KEY, raw, "application/zip")
    st.put_bytes(META_KEY, json.dumps(meta, ensure_ascii=False).encode("utf-8"), "application/json")
    _state["personalized"].clear()
    return meta


def github_configured() -> bool:
    return bool((os.environ.get("ADDIN_GITHUB_REPO") or "").strip())


def sync_from_github(force: bool = False) -> dict[str, Any] | None:
    """Tải gói gốc mới nhất từ GitHub Release (chạy đồng bộ, gọi qua asyncio.to_thread). Trả về meta nếu có bản mới."""
    repo = (os.environ.get("ADDIN_GITHUB_REPO") or "").strip()
    if not repo:
        return None
    tag = (os.environ.get("ADDIN_RELEASE_TAG") or "addin-latest").strip()
    token = (os.environ.get("GITHUB_TOKEN") or "").strip()
    headers = {"Accept": "application/vnd.github+json", "User-Agent": "mospractice-lms"}
    if token:
        headers["Authorization"] = f"Bearer {token}"
    with httpx.Client(timeout=60, follow_redirects=True) as c:
        r = c.get(f"https://api.github.com/repos/{repo}/releases/tags/{tag}", headers=headers)
        if r.status_code != 200:
            raise RuntimeError(f"GitHub trả về {r.status_code} cho release '{tag}' của {repo}" + (" (repo riêng tư cần GITHUB_TOKEN)" if r.status_code == 404 and not token else ""))
        assets = r.json().get("assets", [])
        asset = next((a for a in assets if a.get("name") == ASSET_NAME), None) or next((a for a in assets if a.get("name") == LEGACY_ASSET_NAME), None)
        if not asset:
            raise RuntimeError(f"Release '{tag}' chưa có file {ASSET_NAME}")
        cur = _read_meta() or {}
        if not force and cur.get("assetId") == asset["id"] and cur.get("assetUpdatedAt") == asset.get("updated_at"):
            return None
        dl = c.get(asset["url"], headers={**headers, "Accept": "application/octet-stream"})
        if dl.status_code != 200:
            raise RuntimeError(f"Không tải được file từ GitHub ({dl.status_code})")
        return _store_base(dl.content, "github", {"assetId": asset["id"], "assetUpdatedAt": asset.get("updated_at"), "repo": repo})


async def _maybe_sync(force: bool = False) -> None:
    if not github_configured():
        return
    now = time.time()
    if not force and now - _state["last_sync_try"] < SYNC_INTERVAL_SEC and _read_meta() is not None:
        return
    if not force and now - _state["last_sync_try"] < 60:
        return
    _state["last_sync_try"] = now
    try:
        await asyncio.to_thread(sync_from_github, force)
        _state["last_sync_error"] = ""
    except Exception as ex:
        _state["last_sync_error"] = str(ex)
        log.warning("Đồng bộ add-in từ GitHub lỗi: %s", ex)


def _personalized(request: Request) -> tuple[bytes, dict[str, Any], str]:
    meta = _read_meta()
    if not meta:
        raise HTTPException(503, "Chưa có gói cài add-in trên LMS. Giáo viên cần tải gói gốc lên (hoặc cấu hình đồng bộ GitHub).")
    url = public_server_url(request)
    key = f"{meta['sha256']}|{url}"
    cached = _state["personalized"].get(key)
    if cached:
        return cached, meta, url
    st = _storage()
    bkey = _active_base_key(st)
    if not bkey:
        raise HTTPException(503, "Chưa có gói cài add-in trên LMS.")
    base = st.get_bytes(bkey)
    data = personalize(base, url, meta["sha256"], meta.get("version", ""))
    _state["personalized"].clear()
    _state["personalized"][key] = data
    return data, meta, url


@router.get("/api/addin/info")
async def addin_info(request: Request, refresh: bool = False):
    await _maybe_sync(force=refresh)
    meta = _read_meta()
    out: dict[str, Any] = {
        "available": bool(meta),
        "downloadPath": "/api/addin/download",
        "githubConfigured": github_configured(),
        "lastSyncError": _state["last_sync_error"],
    }
    if meta:
        data, _, _ = await asyncio.to_thread(_personalized, request)
        out.update({
            "version": meta.get("version"),
            "source": meta.get("source"),
            "updatedAt": meta.get("updatedAt"),
            "size": len(data),
            "sha256": hashlib.sha256(data).hexdigest(),
            "baseSha256": meta.get("sha256"),
        })
    return out


@router.get("/api/addin/download")
async def addin_download(request: Request):
    await _maybe_sync()
    data, meta, _url = await asyncio.to_thread(_personalized, request)
    return Response(
        data,
        media_type="application/zip",
        headers={
            "Content-Disposition": 'attachment; filename="MosPractice-Student.zip"',
            "X-Content-SHA256": hashlib.sha256(data).hexdigest(),
            "Cache-Control": "no-store",
        },
    )


@router.post("/api/addin/upload")
async def addin_upload(file: UploadFile = File(...), user: dict = Depends(require_teacher)):
    raw = await file.read()
    meta = await asyncio.to_thread(_store_base, raw, "upload", {"uploadedBy": user.get("username", "")})
    return {"ok": True, **meta}


@router.post("/api/addin/sync-github")
async def addin_sync(user: dict = Depends(require_teacher)):
    if not github_configured():
        raise HTTPException(400, "Chưa cấu hình ADDIN_GITHUB_REPO trên máy chủ")
    try:
        meta = await asyncio.to_thread(sync_from_github, True)
    except Exception as ex:
        _state["last_sync_error"] = str(ex)
        raise HTTPException(502, str(ex))
    _state["last_sync_error"] = ""
    return {"ok": True, **(meta or (_read_meta() or {}))}
