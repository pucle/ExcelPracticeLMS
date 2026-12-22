"""Object storage abstraction: local disk (dev) & Backblaze B2 / S3-compatible (prod).

Phase 1 rules:
- Private bucket by default (exam packages, submission snapshots, cold JSONL.gz archives, Neon pg_dump backups).
- Short-lived presigned URLs issued by backend after permission verification.
- Separate optional public bucket (S3_PUBLIC_BUCKET / S3_PUBLIC_BASE_URL) strictly for static assets (avatars, exam images).
- Structured object keys: {app}/{category}/{YYYY-MM}/{entity_id}/{filename}.
"""
import gzip
import json
import os
import re
from datetime import datetime, timezone
from pathlib import Path
from typing import Any


def build_object_key(app: str, category: str, entity_id: str, filename: str, when: datetime | None = None) -> str:
    """Build deterministic structured B2 key: {app}/{category}/{YYYY-MM}/{entity_id}/{filename}."""
    dt = when or datetime.now(timezone.utc)
    safe_app = re.sub(r"[^a-z0-9_-]", "", (app or "excel").lower()) or "excel"
    safe_cat = re.sub(r"[^a-z0-9_-]", "", (category or "misc").lower()) or "misc"
    safe_ent = re.sub(r"[^a-zA-Z0-9_.-]", "_", (entity_id or "default"))
    safe_fn = re.sub(r"[^a-zA-Z0-9_.-]", "_", Path(filename or "file.bin").name)
    return f"{safe_app}/{safe_cat}/{dt.strftime('%Y-%m')}/{safe_ent}/{safe_fn}"


class StorageBackend:
    def put_bytes(self, key: str, data: bytes, content_type: str = "application/octet-stream") -> str:
        raise NotImplementedError

    def get_bytes(self, key: str) -> bytes:
        raise NotImplementedError

    def exists(self, key: str) -> bool:
        raise NotImplementedError

    def delete(self, key: str) -> None:
        raise NotImplementedError

    def presign_get(self, key: str, expires_sec: int = 300) -> str | None:
        return None

    def presign_put(self, key: str, content_type: str = "application/octet-stream", expires_sec: int = 300) -> str | None:
        return None

    def put_jsonl_gz(self, key: str, records: list[dict[str, Any]]) -> str:
        raw = "\n".join(json.dumps(r, ensure_ascii=False) for r in records).encode("utf-8")
        return self.put_bytes(key, gzip.compress(raw), content_type="application/gzip")

    def get_jsonl_gz(self, key: str) -> list[dict[str, Any]]:
        raw = gzip.decompress(self.get_bytes(key)).decode("utf-8")
        return [json.loads(line) for line in raw.splitlines() if line.strip()]

    def list_prefix_stats(self, prefix: str = "") -> dict[str, int]:
        return {"objects": 0, "bytes": 0}

    def delete_prefix(self, prefix: str) -> int:
        return 0

    def delete_keys(self, keys: list[str]) -> int:
        deleted = 0
        for k in keys:
            if not k:
                continue
            try:
                self.delete(k)
                deleted += 1
            except Exception:
                pass
        return deleted


class LocalStorage(StorageBackend):
    def __init__(self, root: Path):
        self.root = root
        self.root.mkdir(parents=True, exist_ok=True)

    def _path(self, key: str) -> Path:
        clean = key.lstrip("/").replace("..", "_")
        p = (self.root / clean).resolve()
        if not str(p).startswith(str(self.root.resolve())):
            raise ValueError("Invalid storage key")
        return p

    def put_bytes(self, key: str, data: bytes, content_type: str = "application/octet-stream") -> str:
        p = self._path(key)
        p.parent.mkdir(parents=True, exist_ok=True)
        p.write_bytes(data)
        return key.lstrip("/")

    def get_bytes(self, key: str) -> bytes:
        return self._path(key).read_bytes()

    def exists(self, key: str) -> bool:
        return self._path(key).exists()

    def delete(self, key: str) -> None:
        p = self._path(key)
        if p.exists():
            p.unlink()

    def list_prefix_stats(self, prefix: str = "") -> dict[str, int]:
        base = self._path(prefix) if prefix else self.root
        if not base.exists():
            return {"objects": 0, "bytes": 0}
        count = 0
        total = 0
        for p in base.rglob("*"):
            if p.is_file():
                count += 1
                total += p.stat().st_size
        return {"objects": count, "bytes": total}

    def delete_prefix(self, prefix: str) -> int:
        if not prefix or not prefix.strip("/"):
            return 0
        base = self._path(prefix)
        if not base.exists():
            return 0
        deleted = 0
        if base.is_file():
            base.unlink()
            return 1
        for p in sorted(base.rglob("*"), reverse=True):
            if p.is_file():
                p.unlink()
                deleted += 1
            elif p.is_dir():
                try:
                    p.rmdir()
                except OSError:
                    pass
        try:
            base.rmdir()
        except OSError:
            pass
        return deleted


class S3Storage(StorageBackend):
    """Backblaze B2 / S3-compatible private or public bucket storage."""

    def __init__(self, bucket_env: str = "S3_BUCKET", public_base_url: str = ""):
        import boto3
        from botocore.config import Config

        self.bucket = os.environ[bucket_env]
        self.public_base_url = public_base_url.rstrip("/")
        kwargs: dict[str, Any] = {
            "aws_access_key_id": os.environ.get("S3_ACCESS_KEY_ID"),
            "aws_secret_access_key": os.environ.get("S3_SECRET_ACCESS_KEY"),
            "region_name": os.environ.get("S3_REGION", "us-west-004"),
            "config": Config(signature_version="s3v4"),
        }
        endpoint = os.environ.get("S3_ENDPOINT_URL", "").strip()
        if endpoint:
            kwargs["endpoint_url"] = endpoint
        self.client = boto3.client("s3", **kwargs)

    def put_bytes(self, key: str, data: bytes, content_type: str = "application/octet-stream") -> str:
        clean = key.lstrip("/")
        self.client.put_object(Bucket=self.bucket, Key=clean, Body=data, ContentType=content_type)
        return clean

    def get_bytes(self, key: str) -> bytes:
        resp = self.client.get_object(Bucket=self.bucket, Key=key.lstrip("/"))
        return resp["Body"].read()

    def exists(self, key: str) -> bool:
        try:
            self.client.head_object(Bucket=self.bucket, Key=key.lstrip("/"))
            return True
        except Exception:
            return False

    def delete(self, key: str) -> None:
        self.client.delete_object(Bucket=self.bucket, Key=key.lstrip("/"))

    def presign_get(self, key: str, expires_sec: int = 300) -> str | None:
        clean = key.lstrip("/")
        if self.public_base_url:
            return f"{self.public_base_url}/{clean}"
        ttl = max(30, min(3600, int(expires_sec)))
        return self.client.generate_presigned_url(
            "get_object",
            Params={"Bucket": self.bucket, "Key": clean},
            ExpiresIn=ttl,
        )

    def presign_put(self, key: str, content_type: str = "application/octet-stream", expires_sec: int = 300) -> str | None:
        clean = key.lstrip("/")
        ttl = max(30, min(1800, int(expires_sec)))
        return self.client.generate_presigned_url(
            "put_object",
            Params={"Bucket": self.bucket, "Key": clean, "ContentType": content_type},
            ExpiresIn=ttl,
        )

    def list_prefix_stats(self, prefix: str = "") -> dict[str, int]:
        count = 0
        total = 0
        paginator = self.client.get_paginator("list_objects_v2")
        for page in paginator.paginate(Bucket=self.bucket, Prefix=prefix.lstrip("/")):
            for obj in page.get("Contents") or []:
                count += 1
                total += int(obj.get("Size") or 0)
        return {"objects": count, "bytes": total}

    def delete_prefix(self, prefix: str) -> int:
        clean = (prefix or "").lstrip("/")
        if not clean:
            return 0
        deleted = 0
        paginator = self.client.get_paginator("list_objects_v2")
        for page in paginator.paginate(Bucket=self.bucket, Prefix=clean):
            objs = [{"Key": o["Key"]} for o in (page.get("Contents") or []) if o.get("Key")]
            if objs:
                self.client.delete_objects(Bucket=self.bucket, Delete={"Objects": objs})
                deleted += len(objs)
        return deleted


def get_storage(data_dir: Path | None = None) -> StorageBackend:
    """Private bucket for exam packages, submission snapshots, cold archives, and DB backups."""
    backend = os.environ.get("STORAGE_BACKEND", "local").strip().lower()
    if backend == "s3":
        return S3Storage("S3_BUCKET")
    root = (data_dir or Path(os.environ.get("LMS_DATA", "data"))) / "storage"
    return LocalStorage(root)


def get_public_storage(data_dir: Path | None = None) -> StorageBackend:
    """Public static bucket (optional Cloudflare CDN) strictly for avatars and public exam media."""
    backend = os.environ.get("STORAGE_BACKEND", "local").strip().lower()
    if backend == "s3" and os.environ.get("S3_PUBLIC_BUCKET", "").strip():
        return S3Storage("S3_PUBLIC_BUCKET", public_base_url=os.environ.get("S3_PUBLIC_BASE_URL", ""))
    root = (data_dir or Path(os.environ.get("LMS_DATA", "data"))) / "public_storage"
    return LocalStorage(root)
