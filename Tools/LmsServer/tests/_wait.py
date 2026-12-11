import time


def wait_status(client, room_id, headers, status, timeout=3.0):
    """Sau khi người cuối cùng nộp bài, máy chủ trả lời ngay và khoá câu hỏi ở nền (~0.1s). Chờ tới khi đúng trạng thái."""
    deadline = time.time() + timeout
    st = {}
    while time.time() < deadline:
        st = client.get(f"/api/live/rooms/{room_id}/state", headers=headers).json()
        if st.get("status") == status:
            return st
        time.sleep(0.05)
    return st
