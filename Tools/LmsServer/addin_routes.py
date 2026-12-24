"""Phát gói cài add-in cho học viên ngay trên LMS (tối ưu bộ nhớ thấp cho Render 512MB).

Kiến trúc streaming qua đĩa (KHÔNG giữ file zip trong RAM):
- /api/addin/info: chỉ đọc meta.json (~1 KB), trả về ngay (<5ms), KHÔNG bao giờ nén/đọc gói zip trong RAM.
- /api/addin/download: tạo gói cá nhân hóa trên đĩa tạm (copy stream từng chunk 64 KB) và trả FileResponse streaming.
- sync_from_github & upload: tải stream trực tiếp xuống đĩa tạm, kiểm tra zip từ đường dẫn đĩa, tính SHA-256 theo chunk.
"""
from __future__ import annotations

import asyncio
import hashlib
import json
import logging
import os
import shutil
import tempfile
import time
import zipfile
from datetime import datetime, timezone
from pathlib import Path
from typing import Any

import httpx
from fastapi import APIRouter, Depends, File, HTTPException, Request, UploadFile
from fastapi.responses import FileResponse

from auth import require_teacher
from storage import get_storage

log = logging.getLogger("addin")
router = APIRouter()

BASE_KEY = "addin/MosPractice-Student-base.zip"
LEGACY_BASE_KEY = "addin/ExcelPractice-Student-base.zip"
META_KEY = "addin/meta.json"
ASSET_NAME = "MosPractice-Student-base.zip"
LEGACY_ASSET_NAME = "ExcelPractice-Student-base.zip"
MAX_BYTES = 150 * 1024 * 1024
SYNC_INTERVAL_SEC = 600
CHUNK_SIZE = 256 * 1024

_state: dict[str, Any] = {"last_sync_try": 0.0, "last_sync_error": "", "syncing": False}


def _data_dir() -> Path:
    return Path(os.environ.get("LMS_DATA", "data"))


def _cache_dir() -> Path:
    d = _data_dir() / "_addin_cache"
    d.mkdir(parents=True, exist_ok=True)
    return d


def _storage():
    return get_storage(_data_dir())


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
    env = (os.environ.get("PUBLIC_API_URL") or "").strip().rstrip("/")
    if env:
        return env
    proto = (request.headers.get("x-forwarded-proto") or request.url.scheme or "https").split(",")[0].strip()
    host = (request.headers.get("x-forwarded-host") or request.headers.get("host") or request.url.netloc).split(",")[0].strip()
    return f"{proto}://{host}"


def _norm(name: str) -> str:
    return name.replace("\\", "/")


def _sha256_file(path: Path) -> str:
    h = hashlib.sha256()
    with path.open("rb") as f:
        while True:
            chunk = f.read(CHUNK_SIZE)
            if not chunk:
                break
            h.update(chunk)
    return h.hexdigest()


def validate_base_zip_file(zip_path: Path) -> dict[str, Any]:
    size = zip_path.stat().st_size
    if size > MAX_BYTES:
        raise HTTPException(413, "File quá lớn")
    try:
        with zipfile.ZipFile(zip_path, "r") as z:
            names = [_norm(n) for n in z.namelist()]
            if "Install.cmd" not in names:
                raise HTTPException(400, "Gói cài không hợp lệ: thiếu Install.cmd ở thư mục gốc của file zip")
            if not any(n.lower().startswith("app/") and n.lower().endswith(".xll") for n in names):
                raise HTTPException(400, "Gói cài không hợp lệ: thiếu file .xll trong thư mục app/")
            version = ""
            for n in z.namelist():
                if _norm(n) == "version.txt":
                    version = z.read(n).decode("utf-8-sig", "ignore").strip()[:60]
    except zipfile.BadZipFile:
        raise HTTPException(400, "Không phải file .zip hợp lệ")
    return {"version": version or "không rõ", "fileCount": len(names), "size": size}


def personalize_to_file(base_path: Path, out_path: Path, server_url: str, base_sha: str, version: str) -> None:
    """Chép stream từng entry từ đĩa sang đĩa, gắn lms-server.txt (tốn < 4 MB RAM)."""
    tmp_out = out_path.with_suffix(".tmp")
    with zipfile.ZipFile(base_path, "r") as zin:
        backslash = any("\\" in n for n in zin.namelist())
        sep = "\\" if backslash else "/"
        with zipfile.ZipFile(tmp_out, "w", compression=zipfile.ZIP_DEFLATED) as zout:
            for info in zin.infolist():
                norm = _norm(info.filename)
                if norm in ("lms-server.txt", "app/lms-server.txt", "THONG-TIN-GOI-CAI.txt"):
                    continue
                if info.is_dir():
                    zout.writestr(info, b"")
                    continue
                # Stream entry directly without loading whole zip into RAM
                dest_info = zipfile.ZipInfo(info.filename, date_time=info.date_time)
                dest_info.external_attr = info.external_attr
                # Avoid re-compressing already-compressed binaries (.exe/.xll/.zip) to save CPU & RAM
                low = norm.lower()
                dest_info.compress_type = zipfile.ZIP_STORED if low.endswith((".exe", ".xll", ".zip", ".png", ".jpg")) else zipfile.ZIP_DEFLATED
                with zin.open(info, "r") as src, zout.open(dest_info, "w") as dst:
                    shutil.copyfileobj(src, dst, CHUNK_SIZE)
            zout.writestr("lms-server.txt", server_url + "\r\n")
            zout.writestr(f"app{sep}lms-server.txt", server_url + "\r\n")
            zout.writestr(
                "THONG-TIN-GOI-CAI.txt",
                "Goi cai dat MosPractice - Excel Add-in (tai tu LMS)\r\n"
                f"Phien ban goc : {version}\r\n"
                f"SHA-256 goi goc: {base_sha}\r\n"
                f"May chu LMS   : {server_url}\r\n"
                f"Tao luc       : {datetime.now(timezone.utc).isoformat()}\r\n",
            )
    os.replace(tmp_out, out_path)


def _clear_disk_cache() -> None:
    cdir = _cache_dir()
    for p in cdir.glob("*.zip"):
        try:
            p.unlink()
        except OSError:
            pass


def _store_base_file(tmp_path: Path, source: str, extra: dict[str, Any] | None = None) -> dict[str, Any]:
    check = validate_base_zip_file(tmp_path)
    sha = _sha256_file(tmp_path)
    meta = {
        "version": check["version"],
        "size": check["size"],
        "sha256": sha,
        "updatedAt": datetime.now(timezone.utc).isoformat(),
        "source": source,
        **(extra or {}),
    }
    st = _storage()
    # Keep a local disk copy for fast streaming personalization
    local_base = _cache_dir() / f"base_{sha[:16]}.zip"
    shutil.copyfile(tmp_path, local_base)
    st.put_bytes(BASE_KEY, tmp_path.read_bytes(), "application/zip")
    st.put_bytes(META_KEY, json.dumps(meta, ensure_ascii=False).encode("utf-8"), "application/json")
    for p in _cache_dir().glob("pers_*.zip"):
        try:
            p.unlink()
        except OSError:
            pass
    return meta


def github_configured() -> bool:
    return bool((os.environ.get("ADDIN_GITHUB_REPO") or "").strip())


def _parse_sha256_text(text: str) -> str:
    tok = (text or "").strip().split()
    if not tok:
        return ""
    cand = tok[0].strip().lower()
    if len(cand) == 64 and all(c in "0123456789abcdef" for c in cand):
        return cand
    return ""


def _fetch_direct_sha256(c: httpx.Client, repo: str, tag: str, asset_name: str) -> str:
    url = f"https://github.com/{repo}/releases/download/{tag}/{asset_name}.sha256"
    try:
        r = c.get(url)
        if r.status_code == 200:
            return _parse_sha256_text(r.text)
    except Exception:
        pass
    return ""


def _sync_from_github_direct(
    c: httpx.Client, repo: str, tag: str, cur: dict[str, Any], force: bool
) -> dict[str, Any] | None:
    """Đồng bộ qua URL tải trực tiếp của GitHub Release (không tốn quota api.github.com 60 req/giờ)."""
    remote_sha = _fetch_direct_sha256(c, repo, tag, ASSET_NAME)
    asset_name = ASSET_NAME
    if not remote_sha:
        remote_sha = _fetch_direct_sha256(c, repo, tag, LEGACY_ASSET_NAME)
        asset_name = LEGACY_ASSET_NAME
    if not remote_sha:
        return None  # Không có file .sha256 công khai -> quay về nhánh API (hỗ trợ repo private)

    setup_sha = _fetch_direct_sha256(c, repo, tag, "MosPractice-Setup.exe")
    cur_sha = str(cur.get("sha256") or "").strip().lower()
    if not force and cur_sha == remote_sha:
        if setup_sha and str(cur.get("setupSha256") or "") != setup_sha:
            updated = {**cur, "setupSha256": setup_sha}
            _storage().put_bytes(META_KEY, json.dumps(updated, ensure_ascii=False).encode("utf-8"), "application/json")
            return updated
        return None

    dl_url = f"https://github.com/{repo}/releases/download/{tag}/{asset_name}"
    with tempfile.NamedTemporaryFile(suffix=".zip", delete=False) as tf:
        tmp_path = Path(tf.name)
    try:
        with c.stream("GET", dl_url) as dl:
            if dl.status_code != 200:
                raise RuntimeError(f"Không tải được file từ GitHub Release ({dl.status_code}): {dl_url}")
            written = 0
            with tmp_path.open("wb") as out_f:
                for chunk in dl.iter_bytes(CHUNK_SIZE):
                    written += len(chunk)
                    if written > MAX_BYTES:
                        raise RuntimeError("Gói trên GitHub vượt quá giới hạn dung lượng cho phép")
                    out_f.write(chunk)
        extra: dict[str, Any] = {"repo": repo, "syncMethod": "direct-release"}
        if setup_sha:
            extra["setupSha256"] = setup_sha
        return _store_base_file(tmp_path, "github", extra)
    finally:
        try:
            tmp_path.unlink(missing_ok=True)
        except OSError:
            pass


def sync_from_github(force: bool = False) -> dict[str, Any] | None:
    repo = (os.environ.get("ADDIN_GITHUB_REPO") or "").strip()
    if not repo:
        return None
    tag = (os.environ.get("ADDIN_RELEASE_TAG") or "addin-latest").strip()
    token = (os.environ.get("GITHUB_TOKEN") or "").strip()
    headers = {"Accept": "application/vnd.github+json", "User-Agent": "mospractice-lms"}
    if token:
        headers["Authorization"] = f"Bearer {token}"
    cur = _read_meta() or {}
    with httpx.Client(timeout=120, follow_redirects=True) as c:
        # Ưu tiên tải qua URL trực tiếp GitHub Release (.sha256) để tránh lỗi 403 rate-limit của api.github.com trên IP dùng chung của Render
        if not token:
            try:
                direct_res = _sync_from_github_direct(c, repo, tag, cur, force)
                if direct_res is not None:
                    return direct_res
                # Nếu .sha256 đọc được và khớp local thì không cần gọi api.github.com nữa
                if cur.get("sha256") and _fetch_direct_sha256(c, repo, tag, ASSET_NAME) == str(cur.get("sha256") or "").strip().lower():
                    return None
            except Exception as ex:
                log.warning("Đồng bộ trực tiếp GitHub Release lỗi, chuyển sang API: %s", ex)

        r = c.get(f"https://api.github.com/repos/{repo}/releases/tags/{tag}", headers=headers)
        if r.status_code != 200:
            # Fallback cuối cùng nếu API trả 403/429 mà lúc đầu chưa kịp thử direct (ví dụ có token hết hạn)
            if r.status_code in (403, 429):
                direct_res = _sync_from_github_direct(c, repo, tag, cur, force)
                if direct_res is not None:
                    return direct_res
            raise RuntimeError(f"GitHub trả về {r.status_code} cho release '{tag}' của {repo}")
        assets = r.json().get("assets", [])
        asset = next((a for a in assets if a.get("name") == ASSET_NAME), None) or next((a for a in assets if a.get("name") == LEGACY_ASSET_NAME), None)
        if not asset:
            raise RuntimeError(f"Release '{tag}' chưa có file {ASSET_NAME}")
        if not force and cur.get("assetId") == asset["id"] and cur.get("assetUpdatedAt") == asset.get("updated_at"):
            return None
        setup_sha = _fetch_direct_sha256(c, repo, tag, "MosPractice-Setup.exe")
        with tempfile.NamedTemporaryFile(suffix=".zip", delete=False) as tf:
            tmp_path = Path(tf.name)
        try:
            with c.stream("GET", asset["url"], headers={**headers, "Accept": "application/octet-stream"}) as dl:
                if dl.status_code != 200:
                    raise RuntimeError(f"Không tải được file từ GitHub ({dl.status_code})")
                written = 0
                with tmp_path.open("wb") as out_f:
                    for chunk in dl.iter_bytes(CHUNK_SIZE):
                        written += len(chunk)
                        if written > MAX_BYTES:
                            raise RuntimeError("Gói trên GitHub vượt quá giới hạn dung lượng cho phép")
                        out_f.write(chunk)
            extra = {"assetId": asset["id"], "assetUpdatedAt": asset.get("updated_at"), "repo": repo}
            if setup_sha:
                extra["setupSha256"] = setup_sha
            return _store_base_file(tmp_path, "github", extra)
        finally:
            try:
                tmp_path.unlink(missing_ok=True)
            except OSError:
                pass


def _trigger_background_sync(force: bool = False) -> None:
    if not github_configured() or _state["syncing"]:
        return
    now = time.time()
    if not force and now - _state["last_sync_try"] < SYNC_INTERVAL_SEC and _read_meta() is not None:
        return
    if not force and now - _state["last_sync_try"] < 60:
        return
    _state["last_sync_try"] = now
    _state["syncing"] = True

    async def _runner():
        try:
            await asyncio.to_thread(sync_from_github, force)
            _state["last_sync_error"] = ""
        except Exception as ex:
            _state["last_sync_error"] = str(ex)
            log.warning("Đồng bộ add-in từ GitHub lỗi: %s", ex)
        finally:
            _state["syncing"] = False

    try:
        asyncio.get_running_loop().create_task(_runner())
    except RuntimeError:
        _state["syncing"] = False


def _ensure_personalized_file(request: Request) -> tuple[Path, dict[str, Any]]:
    meta = _read_meta()
    if not meta:
        raise HTTPException(503, "Chưa có gói cài add-in trên LMS. Giáo viên cần tải gói gốc lên hoặc bấm Đồng bộ GitHub.")
    url = public_server_url(request)
    sha = str(meta.get("sha256") or "")
    url_hash = hashlib.sha256(url.encode("utf-8")).hexdigest()[:12]
    out_path = _cache_dir() / f"pers_{sha[:16]}_{url_hash}.zip"
    if out_path.exists() and out_path.stat().st_size > 0:
        return out_path, meta

    base_local = _cache_dir() / f"base_{sha[:16]}.zip"
    if not base_local.exists():
        st = _storage()
        bkey = _active_base_key(st)
        if not bkey:
            raise HTTPException(503, "Chưa có gói cài add-in trên LMS.")
        base_local.write_bytes(st.get_bytes(bkey))

    personalize_to_file(base_local, out_path, url, sha, str(meta.get("version", "")))
    return out_path, meta


@router.get("/api/addin/update-manifest")
async def addin_update_manifest(request: Request):
    """Lightweight, zero-DB-query update manifest for MosPractice.Desktop & Add-in auto-updater."""
    from fastapi.responses import JSONResponse
    _trigger_background_sync(force=False)
    here = Path(__file__).resolve().parent
    ver_file = here / "VERSION" if (here / "VERSION").exists() else here.parent.parent / "VERSION"
    repo_ver = ver_file.read_text(encoding="utf-8").strip() if ver_file.exists() else "2.0.0"
    meta = _read_meta() or {}
    latest = str(meta.get("version") or repo_ver)
    repo = (os.environ.get("ADDIN_GITHUB_REPO") or "").strip()
    tag = (os.environ.get("ADDIN_RELEASE_TAG") or "addin-latest").strip()
    setup_url = (
        f"https://github.com/{repo}/releases/download/{tag}/MosPractice-Setup.exe"
        if repo else f"{public_server_url(request)}/api/addin/download"
    )
    mac_arm64_url = f"https://github.com/{repo}/releases/download/{tag}/MosPractice-macOS-arm64.tar.gz" if repo else ""
    mac_x64_url = f"https://github.com/{repo}/releases/download/{tag}/MosPractice-macOS-x64.tar.gz" if repo else ""
    linux_x64_url = f"https://github.com/{repo}/releases/download/{tag}/MosPractice-Linux-x64.tar.gz" if repo else ""
    dock_mode = (os.environ.get("MOSPRACTICE_DOCK_MODE") or "float").strip().lower()
    if dock_mode not in ("float", "appbar", "off"):
        dock_mode = "float"
    allow_appbar = (os.environ.get("MOSPRACTICE_ALLOW_APPBAR") or "false").strip().lower() == "true"
    payload = {
        "latestVersion": latest,
        "minSupportedVersion": "1.0.0",
        "dockMode": dock_mode if allow_appbar else "float",
        "allowAppBar": allow_appbar,
        "killAppBar": not allow_appbar,
        "releaseDate": meta.get("updatedAt") or datetime.now(timezone.utc).isoformat(),
        "releaseNotes": [
            "Liên thông Study Guide & Saved Tests mở thẳng trong Office bằng 1 bấm",
            "Đăng nhập & đồng bộ 'Bài của tôi' (lưu phiên an toàn DPAPI)",
            "Chuẩn hóa gói đề .mospractice cho cả Excel, Word, PowerPoint",
            "Bộ cài 1 file MosPractice-Setup.exe kèm màn hình chọn Word / Excel / PowerPoint",
            "Hệ thống kiểm tra & cập nhật phiên bản tự động",
        ],
        "downloadUrl": f"{public_server_url(request)}/api/addin/download",
        "setupExeUrl": setup_url,
        "setupSha256": str(meta.get("setupSha256") or ""),
        "channel": "stable",
        "macArm64Url": mac_arm64_url,
        "macX64Url": mac_x64_url,
        "linuxX64Url": linux_x64_url,
        "sha256": str(meta.get("sha256") or ""),
        "size": int(meta.get("size") or 0),
        "required": False,
        "platform": "windows",
        "arch": "x64",
    }
    etag = '"' + hashlib.sha256(f"{latest}|{payload['releaseDate']}|{payload['sha256']}".encode("utf-8")).hexdigest()[:16] + '"'
    return JSONResponse(
        content=payload,
        headers={
            "Content-Type": "application/json; charset=utf-8",
            "Cache-Control": "no-store, max-age=0",
            "ETag": etag,
        },
    )


_dock_telemetry_counts: dict[str, int] = {"loop_breaker_tripped": 0, "self_heal_triggered": 0, "fallback_float": 0}


@router.get("/api/addin/client-config")
async def addin_client_config():
    """Remote feature-flag & kill-switch endpoint checked by Desktop and Excel-DNA Add-in at startup."""
    dock_mode = (os.environ.get("MOSPRACTICE_DOCK_MODE") or "float").strip().lower()
    if dock_mode not in ("float", "appbar", "off"):
        dock_mode = "float"
    allow_appbar = (os.environ.get("MOSPRACTICE_ALLOW_APPBAR") or "false").strip().lower() == "true"
    return {
        "dockMode": dock_mode if allow_appbar else "float",
        "allowAppBar": allow_appbar,
        "killAppBar": not allow_appbar,
        "telemetryCounts": dict(_dock_telemetry_counts),
    }


@router.post("/api/addin/dock-telemetry")
async def addin_dock_telemetry(request: Request):
    """Anonymous counter for loop-breaker / self-heal events (no PII stored)."""
    try:
        body = await request.json()
        evt = str((body or {}).get("event") or "").strip().lower()
        if evt in _dock_telemetry_counts:
            _dock_telemetry_counts[evt] += 1
    except Exception:
        pass
    return {"ok": True}


@router.get("/api/addin/info")
async def addin_info(request: Request, refresh: bool = False):
    meta = _read_meta()
    # Non-blocking background sync so opening /tai-add-in NEVER hangs or OOM-kills Render
    _trigger_background_sync(force=refresh)
    out: dict[str, Any] = {
        "available": bool(meta),
        "downloadPath": "/api/addin/download",
        "githubConfigured": github_configured(),
        "githubRepo": (os.environ.get("ADDIN_GITHUB_REPO") or "").strip(),
        "lastSyncError": _state["last_sync_error"],
    }
    if meta:
        out.update({
            "version": meta.get("version"),
            "source": meta.get("source"),
            "updatedAt": meta.get("updatedAt"),
            "size": meta.get("size"),
            "sha256": meta.get("sha256"),
            "baseSha256": meta.get("sha256"),
        })
    return out


@router.get("/api/addin/download")
async def addin_download(request: Request):
    meta = _read_meta()
    if not meta and github_configured():
        try:
            await asyncio.to_thread(sync_from_github, False)
        except Exception as ex:
            _state["last_sync_error"] = str(ex)
    out_path, meta = await asyncio.to_thread(_ensure_personalized_file, request)
    return FileResponse(
        path=str(out_path),
        media_type="application/zip",
        filename="MosPractice-Student.zip",
        headers={
            "X-Content-SHA256": str(meta.get("sha256") or ""),
            "Cache-Control": "no-store",
        },
    )


@router.post("/api/addin/upload")
async def addin_upload(file: UploadFile = File(...), user: dict = Depends(require_teacher)):
    with tempfile.NamedTemporaryFile(suffix=".zip", delete=False) as tf:
        tmp_path = Path(tf.name)
    try:
        written = 0
        with tmp_path.open("wb") as out_f:
            while True:
                chunk = await file.read(CHUNK_SIZE)
                if not chunk:
                    break
                written += len(chunk)
                if written > MAX_BYTES:
                    raise HTTPException(413, "File quá lớn")
                out_f.write(chunk)
        meta = await asyncio.to_thread(_store_base_file, tmp_path, "upload", {"uploadedBy": user.get("username", "")})
        return {"ok": True, **meta}
    finally:
        try:
            tmp_path.unlink(missing_ok=True)
        except OSError:
            pass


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
