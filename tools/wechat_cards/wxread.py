#!/usr/bin/env python
"""wxread.py — 微信桌面版 4.x 本地聊天记录读取工具（单命令版）。

把原来「改 4 个脚本顶部的路径 → 依次手动跑」的流程压缩成一条命令：
    wxread detect            自动定位数据目录 + 本账号 wxid
    wxread keys               从微信进程内存提取数据库密钥
    wxread decrypt            解密需要的库（按需，只解 message/contact/session）
    wxread groups             列出群聊（可按名称过滤）+ 最近活跃时间
    wxread read --group X      按群 + 时间窗读取消息，输出 md/csv/json/txt

所有操作默认自动补前置步骤（缺 key 就提取，缺明文库就解密）。
全程本机处理，不联网、不上传。仅用于读取你自己的微信账号数据。
"""
from __future__ import annotations

import argparse
import csv
import glob
import hashlib
import json
import os
import re
import sqlite3
import subprocess
import sys
import time
from datetime import datetime, timedelta

SCRIPTS = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, SCRIPTS)

STATE_DIR = os.path.join(os.environ.get("LOCALAPPDATA", os.path.expanduser("~")),
                         "WechatChatReader")
STATE_FILE = os.path.join(STATE_DIR, "state.json")
KEYS_FILE = os.path.join(STATE_DIR, "keys", "all_keys.json")
BLOB_CACHE = os.path.join(STATE_DIR, "blobs.json")
PLAIN_DIR = os.path.join(STATE_DIR, "plain")

TYPE_MAP = {
    1: "文本", 3: "图片", 34: "语音", 42: "名片", 43: "视频", 47: "表情",
    48: "位置", 49: "应用消息", 50: "通话", 51: "通话", 52: "通话", 53: "通话",
    10000: "系统消息", 10002: "系统消息",
}
PREFIX_STR = r"^([A-Za-z0-9_\-]+(?:@[A-Za-z0-9_\-]+)?):\n"
PREFIX_RE = re.compile(PREFIX_STR)
PREFIX_RE_B = re.compile(PREFIX_STR.encode())
ZSTD_MAGIC = b"\x28\xb5\x2f\xfd"

_dctx = None
_SENDER_MAP_CACHE: dict[str, dict] = {}
SELF_WXID = ""


# ---------------------------------------------------------------- 基础设施
def log(msg: str) -> None:
    print(msg, flush=True)


def need_zstd() -> None:
    """确保 zstandard 可用（消息体可能是 zstd 压缩）。"""
    global _dctx
    try:
        import zstandard as zstd
    except ImportError:
        log("[*] 缺少 zstandard，正在安装 …")
        subprocess.run([sys.executable, "-m", "pip", "install", "zstandard", "-q"], check=False)
        import zstandard as zstd
    if _dctx is None:
        _dctx = zstd.ZstdDecompressor()


def load_state() -> dict:
    try:
        return json.load(open(STATE_FILE, encoding="utf-8"))
    except Exception:
        return {}


def save_state(**kw) -> None:
    st = load_state()
    st.update(kw)
    os.makedirs(STATE_DIR, exist_ok=True)
    json.dump(st, open(STATE_FILE, "w", encoding="utf-8"), ensure_ascii=False, indent=2)


def to_str(b):
    if b is None:
        return None
    if isinstance(b, str):
        return b
    if isinstance(b, (int, float)):
        return str(b)
    return b.decode("utf-8", "replace")


def try_decompress(blob):
    if not blob:
        return None
    if isinstance(blob, str):
        return blob
    if blob[:4] == ZSTD_MAGIC:
        need_zstd()
        for fn in (lambda: _dctx.decompress(blob),
                   lambda: _dctx.decompressobj().decompress(blob)):
            try:
                return fn()
            except Exception:
                continue
        return None
    return blob


def raw_conn(path: str) -> sqlite3.Connection:
    c = sqlite3.connect(f"file:{path}?mode=ro", uri=True)
    c.text_factory = bytes
    return c


# ---------------------------------------------------------------- 定位数据目录
def wechat_running() -> bool:
    r = subprocess.run(["tasklist", "/FI", "IMAGENAME eq Weixin.exe", "/FO", "CSV", "/NH"],
                       capture_output=True, text=True, errors="replace", encoding="mbcs")
    return "Weixin.exe" in r.stdout


def _ini_candidates():
    """微信把数据根目录写在 %APPDATA%\\Tencent\\xwechat\\config\\*.ini 第一行。"""
    out = []
    cfg = os.path.join(os.environ.get("APPDATA", ""), "Tencent", "xwechat", "config")
    for p in glob.glob(os.path.join(cfg, "*.ini")):
        try:
            txt = open(p, "rb").read().decode("utf-8", "ignore").strip().splitlines()
        except Exception:
            continue
        if not txt:
            continue
        head = txt[0].strip().strip('"')
        for cand in (head, os.path.join(head, "xwechat_files")):
            out.append(cand)
    return out


def _scan_for_db_storage():
    """兜底：在常见根目录里找 */wxid_*/db_storage。"""
    roots = [os.path.expanduser("~"),
             os.path.join(os.path.expanduser("~"), "Documents"),
             os.path.join(os.path.expanduser("~"), "Desktop")]
    found = []
    for root in roots:
        base = os.path.join(root, "xwechat_files")
        found += glob.glob(os.path.join(base, "*", "db_storage"))
    for letter in "DEFGH":
        found += glob.glob(f"{letter}:/xwechat_files/*/db_storage")
    return found


def detect_db_dir(explicit: str | None = None) -> tuple[str, str]:
    """返回 (db_storage 目录, 本账号 wxid)。"""
    cands = []
    if explicit:
        cands.append(explicit)
    cands += _ini_candidates()
    cands += _scan_for_db_storage()
    for c in dict.fromkeys(cands):
        if not c:
            continue
        c = os.path.normpath(c)
        if os.path.basename(c) == "db_storage" and os.path.isdir(c):
            db = c
        elif os.path.isdir(os.path.join(c, "db_storage")):
            db = os.path.join(c, "db_storage")
        else:
            continue
        # wxid 从 xwechat_files\wxid_xxx_abcd\db_storage 里取
        parent = os.path.basename(os.path.dirname(db))
        wxid = parent if parent.startswith("wxid_") else ""
        save_state(db_dir=db, wxid=wxid)
        return os.path.normpath(db), wxid
    raise SystemExit("[!] 找不到微信数据目录。请确认微信已登录过，或用 --db-dir 指定 db_storage 路径。")


def get_ctx(args) -> tuple[str, str]:
    global SELF_WXID
    st = load_state()
    db_dir = getattr(args, "db_dir", None) or st.get("db_dir")
    if not db_dir or not os.path.isdir(db_dir or ""):
        db_dir, _ = detect_db_dir(getattr(args, "db_dir", None))
    wxid = st.get("wxid") or ""
    if not wxid:
        parent = os.path.basename(os.path.dirname(db_dir))
        wxid = parent if parent.startswith("wxid_") else ""
        if wxid:
            save_state(wxid=wxid)
    SELF_WXID = wxid
    return db_dir, wxid


# ---------------------------------------------------------------- 密钥
def extract_keys(db_dir: str, force: bool = False) -> dict:
    if os.path.exists(KEYS_FILE) and not force:
        return json.load(open(KEYS_FILE, encoding="utf-8"))
    if not wechat_running():
        raise SystemExit("[!] 微信（Weixin.exe）没有运行。密钥只存在于登录进程内存里，"
                         "请先打开并登录微信，然后重试。")
    log("[*] 正在从微信进程内存提取密钥（约 10~60 秒）…")
    import fast_extract as fe
    fe.DB_DIR = db_dir
    fe.OUT_KEYS = KEYS_FILE
    fe.BLOB_CACHE = BLOB_CACHE
    os.makedirs(os.path.dirname(KEYS_FILE), exist_ok=True)
    try:
        fe.main()
    except SystemExit as e:
        if e.code:
            raise SystemExit("[!] 密钥提取失败。常见原因：微信刚升级导致 Config.Cipher 格式变化，"
                             "或微信版本非 4.x。可尝试重开微信后再跑一次。")
    return json.load(open(KEYS_FILE, encoding="utf-8"))


def rel_key(info: dict) -> str:
    return info if isinstance(info, str) else ""


def _keys():
    return json.load(open(KEYS_FILE, encoding="utf-8")) if os.path.exists(KEYS_FILE) else {}


def _get_key(keys: dict, rel: str):
    from wcdb_key_tool_windows import _get_key_info, _strip_key_metadata
    return _get_key_info(_strip_key_metadata(keys), rel)


# ---------------------------------------------------------------- 解密
def src_targets(db_dir: str) -> list[str]:
    """需要解密的库（相对 db_storage 的 posix 路径）。"""
    t = [f"message/{os.path.basename(p)}"
         for p in sorted(glob.glob(os.path.join(db_dir, "message", "message_*.db")))]
    for extra in ("contact/contact.db", "session/session.db"):
        if os.path.exists(os.path.join(db_dir, extra)):
            t.append(extra)
    return t


def ensure_plain(db_dir: str, keys: dict, force: bool = False, quiet: bool = False) -> str:
    from wcdb_key_tool_windows import _decrypt_database
    targets = src_targets(db_dir)
    missing = [r for r in targets
               if force or not os.path.exists(os.path.join(PLAIN_DIR, r))
               or os.path.getsize(os.path.join(PLAIN_DIR, r)) == 0]
    if not missing:
        return PLAIN_DIR
    done = 0
    for rel in missing:
        info = _get_key(keys, rel.replace("/", "\\"))
        if not info:
            if not quiet:
                log(f"  SKIP 无密钥: {rel}")
            continue
        src = os.path.join(db_dir, rel)
        dst = os.path.join(PLAIN_DIR, rel)
        os.makedirs(os.path.dirname(dst), exist_ok=True)
        if not quiet:
            log(f"  DECRYPT {rel} ({os.path.getsize(src)/1048576:.1f}MB) …")
        if _decrypt_database(src, dst, bytes.fromhex(info["enc_key"])):
            done += 1
        elif not quiet:
            log(f"  FAIL {rel}")
    if not quiet:
        log(f"[+] 解密完成 {done}/{len(missing)} -> {PLAIN_DIR}")
    return PLAIN_DIR


def prepare(db_dir: str, force_keys: bool = False, force_plain: bool = False) -> dict:
    keys = extract_keys(db_dir, force=force_keys)
    ensure_plain(db_dir, keys, force=force_plain)
    return keys


# ---------------------------------------------------------------- 联系人 / 群
def load_contacts() -> dict:
    p = os.path.join(PLAIN_DIR, "contact", "contact.db")
    m = {}
    if not os.path.exists(p):
        return m
    c = raw_conn(p)
    try:
        for u, nick, remark in c.execute("SELECT username, nick_name, remark FROM contact"):
            u = to_str(u)
            if u:
                m[u] = to_str(remark) or to_str(nick) or u
    except sqlite3.DatabaseError:
        pass
    finally:
        c.close()
    return m


def table_name(username: str) -> str:
    return "Msg_" + hashlib.md5(username.encode()).hexdigest()


def msg_dbs() -> list[str]:
    return sorted(glob.glob(os.path.join(PLAIN_DIR, "message", "message_*.db")))


def group_last_ts(username: str) -> int:
    tbl = table_name(username)
    best = 0
    for db in msg_dbs():
        try:
            c = raw_conn(db)
        except sqlite3.DatabaseError:
            continue
        try:
            if not c.execute("SELECT 1 FROM sqlite_master WHERE type='table' AND name=?",
                             (tbl,)).fetchone():
                continue
            r = c.execute(f'SELECT MAX(create_time) FROM "{tbl}"').fetchone()
            if r and r[0]:
                best = max(best, int(to_str(r[0]) or 0))
        except sqlite3.DatabaseError:
            pass
        finally:
            c.close()
    return best


def list_groups(like: str | None, limit: int, with_ts: bool = True) -> list[dict]:
    contacts = load_contacts()
    rows = []
    for username, name in contacts.items():
        if not username.endswith("@chatroom"):
            continue
        if like:
            kw = like.lower()
            if kw not in name.lower() and kw not in username.lower():
                continue
        rows.append({"username": username, "name": name})
    rows.sort(key=lambda r: r["name"])
    if with_ts:
        for r in rows[:limit]:
            ts = group_last_ts(r["username"])
            r["last_ts"] = ts
            r["last_time"] = datetime.fromtimestamp(ts).strftime("%Y-%m-%d %H:%M") if ts else "（无消息）"
    return rows[:limit]


def resolve_group(query: str, contacts: dict) -> str:
    """把群名 / 部分名 / @chatroom 解析成 username。"""
    if query.endswith("@chatroom"):
        return query
    hits = []
    for u, n in contacts.items():
        if not u.endswith("@chatroom"):
            continue
        if n == query:
            return u
        if query.lower() in n.lower():
            hits.append((u, n))
    if len(hits) == 1:
        return hits[0][0]
    if not hits:
        raise SystemExit(f"[!] 找不到群「{query}」。先用 `wxread groups --like {query}` 看候选。")
    listing = "\n".join(f"  - {n}  ({u})" for u, n in hits)
    raise SystemExit(f"[!]「{query}」匹配到多个群，请写全名或直接用 @chatroom：\n{listing}")


# ---------------------------------------------------------------- 消息解析
def build_sender_map(db_path: str) -> dict:
    """real_sender_id -> wxid。

    首选库内 Name2Id 表（rowid = real_sender_id，权威映射）；
    老版本若无该表，退回全库扫文本消息前缀「wxid_xxx:\\n」实证反推。
    """
    try:
        c = raw_conn(db_path)
    except sqlite3.DatabaseError:
        return {}
    try:
        if c.execute("SELECT 1 FROM sqlite_master WHERE type='table' AND name='Name2Id'").fetchone():
            m = {}
            for rid, un in c.execute("SELECT rowid, user_name FROM Name2Id"):
                un = to_str(un)
                if un:
                    m[int(rid)] = un
            if m:
                return m
        votes: dict = {}
        tables = [to_str(r[0]) for r in c.execute(
            "SELECT name FROM sqlite_master WHERE type='table' AND name LIKE 'Msg_%'")]
        for t in tables:
            try:
                rows = c.execute(
                    f'SELECT real_sender_id, message_content, compress_content FROM "{t}" '
                    f'WHERE local_type & 4294967295 = 1').fetchall()
            except sqlite3.DatabaseError:
                continue
            for sid, mc, comp in rows:
                data = try_decompress(mc or comp)
                if not data:
                    continue
                if isinstance(data, bytes):
                    m2 = PREFIX_RE_B.match(data)
                    if not m2:
                        continue
                    wxid = m2.group(1).decode("utf-8", "replace")
                else:
                    m2 = PREFIX_RE.match(data)
                    if not m2:
                        continue
                    wxid = m2.group(1)
                votes.setdefault(sid, {}).setdefault(wxid, 0)
                votes[sid][wxid] += 1
        return {sid: max(v.items(), key=lambda kv: kv[1])[0] for sid, v in votes.items()}
    finally:
        c.close()


def parse_sysmsg(content: str) -> str | None:
    """把 <sysmsgtemplate> XML 还原成「谁通过谁的二维码入群」这类可读文本。"""
    m = re.search(r"<template><!\[CDATA\[(.*?)\]\]></template>", content, re.S)
    if not m:
        return None
    tmpl = m.group(1)
    vals = {}
    for lm in re.finditer(r'<link\s+name="([^"]+)"[^>]*>(.*?)</link>', content, re.S):
        body = lm.group(2)
        nm = re.search(r"<nickname><!\[CDATA\[(.*?)\]\]></nickname>", body, re.S)
        pl = re.search(r"<plain><!\[CDATA\[(.*?)\]\]></plain>", body, re.S)
        val = (nm.group(1) if nm else (pl.group(1) if pl else "")).strip()
        if val:
            vals[lm.group(1)] = val
    for k, v in vals.items():
        tmpl = tmpl.replace(f"${k}$", v)
    tmpl = re.sub(r"\$[A-Za-z0-9_]+\$", "", tmpl)
    return re.sub(r"\s+", " ", tmpl).strip()


def parse_msg(local_type, raw, contacts: dict) -> tuple[str | None, str, str]:
    ltype = local_type & 0xFFFFFFFF
    type_name = TYPE_MAP.get(ltype, f"类型{ltype}")
    content = to_str(try_decompress(raw)) or ""
    sender = None
    m = PREFIX_RE.match(content)
    if m:
        sender = contacts.get(m.group(1), m.group(1))
        content = content[m.end():]

    if ltype == 1:
        body = content.strip()
    elif ltype in (3, 34, 43, 47):
        body = {"3": "[图片]", "34": "[语音]", "43": "[视频]", "47": "[表情]"}[str(ltype)]
    elif ltype == 42:
        body = "[名片]"
    elif ltype == 48:
        body = "[位置]"
    elif ltype in (10000, 10002):
        body = parse_sysmsg(content) or ""
        if not body:
            body = content.split("\x01")[-1] if "\x01" in content else content
            body = re.sub(r"<[^>]+>", " ", body)
        body = body.strip() or "[系统消息]"
        if len(body) > 200:                     # 入群欢迎里可能列几百人
            body = body[:200] + "…"
        sender = "系统"                          # 系统消息前缀是群 wxid，不代表发言人
    elif ltype == 49:
        t = re.search(r"<title>(.*?)</title>", content, re.S)
        title = t.group(1).strip() if t else ""
        if title:
            body = "[链接/文件] " + title
            # 拍一拍没有可靠 real_sender_id，发言人写在标题里
            pat = re.match(r'^"?(.+?)"?\s*拍了拍', title)
            if pat:
                sender = pat.group(1).strip()
        else:
            app = re.search(r"<appname>(.*?)</appname>", content, re.S)
            body = "[应用消息]" + (f" {app.group(1).strip()}" if app else "")
    else:
        body = f"[{type_name}]" + (f" {content.strip()[:40]}" if content.strip() else "")

    body = re.sub(r"\s*\n\s*", " / ", body).strip()
    return sender, body, type_name


def read_group(username: str, start_ts: int, end_ts: int,
               contacts: dict, self_name: str = "（本人）") -> list[dict]:
    tbl = table_name(username)
    msgs, seen = [], set()
    for db in msg_dbs():
        try:
            c = raw_conn(db)
        except sqlite3.DatabaseError:
            continue
        try:
            if not c.execute("SELECT 1 FROM sqlite_master WHERE type='table' AND name=?",
                             (tbl,)).fetchone():
                continue
            if db not in _SENDER_MAP_CACHE:
                _SENDER_MAP_CACHE[db] = build_sender_map(db)
            smap = _SENDER_MAP_CACHE[db]
            q = (f'SELECT local_id, local_type, real_sender_id, create_time, '
                 f'message_content, compress_content, server_id FROM "{tbl}" '
                 f'WHERE create_time >= ? AND create_time <= ?')
            try:
                rows = c.execute(q, (start_ts, end_ts)).fetchall()
            except sqlite3.DatabaseError:
                q = q.replace(", server_id", "")
                rows = c.execute(q, (start_ts, end_ts)).fetchall()
            for local_id, local_type, sender_id, ctime, mc, comp, *_ in rows:
                sender, body, tname = parse_msg(local_type, mc or comp, contacts)
                if not sender:
                    wxid = smap.get(sender_id)
                    if wxid:
                        sender = self_name if wxid == SELF_WXID else contacts.get(wxid, wxid)
                    else:
                        sender = f"未知成员#{sender_id}"   # 不猜，避免错记成本人
                key = (to_str(local_id), ctime, sender, body)
                if key in seen:
                    continue
                seen.add(key)
                msgs.append({
                    "ts": int(to_str(ctime) or 0),
                    "time": datetime.fromtimestamp(int(to_str(ctime) or 0)).strftime("%Y-%m-%d %H:%M:%S"),
                    "sender": sender,
                    "type": tname,
                    "text": body,
                })
        finally:
            c.close()
    msgs.sort(key=lambda x: x["ts"])
    return msgs


# ---------------------------------------------------------------- 输出
def write_out(msgs_by_group: dict, fmt: str, out_path: str | None, window: str) -> str:
    def md_line(m):
        if m["type"] == "文本":
            return f"- `{m['time'][5:16]}` **{m['sender']}**：{m['text']}"
        return f"- `{m['time'][5:16]}` **{m['sender']}**：{m['text']}"

    if out_path is None:
        ext = {"md": ".md", "json": ".json", "csv": ".csv", "txt": ".txt"}[fmt]
        os.makedirs("exports", exist_ok=True)
        out_path = os.path.join("exports", f"wechat_{datetime.now():%Y%m%d_%H%M%S}{ext}")
    os.makedirs(os.path.dirname(os.path.abspath(out_path)), exist_ok=True)

    if fmt == "json":
        json.dump(msgs_by_group, open(out_path, "w", encoding="utf-8"),
                  ensure_ascii=False, indent=1)
    elif fmt == "csv":
        with open(out_path, "w", encoding="utf-8-sig", newline="") as f:
            w = csv.writer(f)
            w.writerow(["群", "时间", "发送者", "类型", "内容"])
            for g, msgs in msgs_by_group.items():
                for m in msgs:
                    w.writerow([g, m["time"], m["sender"], m["type"], m["text"]])
    elif fmt == "txt":
        lines = [f"# {window}"]
        for g, msgs in msgs_by_group.items():
            lines.append(f"\n===== {g} （{len(msgs)} 条） =====")
            lines += [f"[{m['time']}] {m['sender']}: {m['text']}" for m in msgs]
        open(out_path, "w", encoding="utf-8").write("\n".join(lines))
    else:
        lines = [f"# 微信聊天记录  {window}\n"]
        for g, msgs in msgs_by_group.items():
            lines.append(f"\n## {g} — 共 {len(msgs)} 条\n")
            lines += [md_line(m) for m in msgs]
        open(out_path, "w", encoding="utf-8").write("\n".join(lines))
    return out_path


# ---------------------------------------------------------------- 子命令
def cmd_detect(args):
    db, wxid = detect_db_dir(args.db_dir)
    ok_dir = os.path.isdir(db)
    log(f"db_dir : {db}")
    log(f"wxid   : {wxid or '（未识别）'}")
    log(f"微信运行: {'是' if wechat_running() else '否（提取密钥时需要打开微信）'}")
    log(f"消息库 : {len(glob.glob(os.path.join(db, 'message', 'message_*.db')))} 个")
    log(f"状态目录: {STATE_DIR}")
    log(f"已缓存密钥: {'有' if os.path.exists(KEYS_FILE) else '无'}")
    return 0 if ok_dir else 1


def cmd_keys(args):
    db, _ = get_ctx(args)
    keys = extract_keys(db, force=args.force)
    log(f"[+] {len(keys)} 个库的密钥 -> {KEYS_FILE}")
    for rel, info in list(keys.items())[:8]:
        log(f"    {rel}  {info.get('size_mb', '?')}MB")
    return 0


def cmd_decrypt(args):
    db, _ = get_ctx(args)
    prepare(db, force_keys=args.force, force_plain=args.force)
    return 0


def cmd_groups(args):
    db, _ = get_ctx(args)
    prepare(db)
    rows = list_groups(args.like, args.limit)
    if not rows:
        log("[!] 没有匹配的群。")
        return 1
    log(f"共 {len(rows)} 个群（按名称）：\n")
    for r in rows:
        log(f"  {r['name']:<28} {r['last_time']:<18} {r['username']}")
    return 0


def cmd_read(args):
    db, wxid = get_ctx(args)
    prepare(db)
    contacts = load_contacts()

    if args.start:
        start = datetime.strptime(args.start, "%Y-%m-%d" if len(args.start) <= 10 else "%Y-%m-%d %H:%M")
    elif args.days:
        start = datetime.now() - timedelta(days=args.days)
    else:
        start = datetime.now() - timedelta(days=7)
    end = (datetime.strptime(args.end, "%Y-%m-%d" if len(args.end) <= 10 else "%Y-%m-%d %H:%M")
           + timedelta(days=1) if args.end else datetime.now() + timedelta(minutes=1))

    groups = args.group or []
    targets = []
    if not groups and not args.all:
        raise SystemExit("[!] 用 --group 指定群名（可多次），或 --all 读全部群。")
    if args.all or groups == ["ALL"]:
        targets = [r["username"] for r in list_groups(None, 9999, with_ts=False)]
        names = {r["username"]: r["name"] for r in list_groups(None, 9999, with_ts=False)}
    else:
        names = {}
        for g in groups:
            u = resolve_group(g, contacts)
            names[u] = contacts.get(u, g)
            targets.append(u)

    window = f"{start:%Y-%m-%d %H:%M} ~ {end:%Y-%m-%d %H:%M}"
    log(f"[*] 时间窗 {window}，共 {len(targets)} 个群")
    result, total = {}, 0
    for u in targets:
        msgs = read_group(u, int(start.timestamp()), int(end.timestamp()), contacts)
        if args.limit:
            msgs = msgs[-args.limit:]
        result[names.get(u, u)] = msgs
        total += len(msgs)
        log(f"  {names.get(u, u)}: {len(msgs)} 条")
    if not total:
        log("[!] 该时间窗内没有消息。可能是：时间窗不对 / 群是历史的 / 明文库不是最新（微信运行中时先关掉微信再 --force 解密）。")
    path = write_out(result, args.format, args.out, window)
    log(f"[+] 已保存 {total} 条 -> {path}")
    return 0


def main():
    ap = argparse.ArgumentParser(
        prog="wxread", description="微信 4.x 本地聊天记录读取（纯本地，不上传）")
    ap.add_argument("--db-dir", help="db_storage 目录（一般自动检测）")
    sub = ap.add_subparsers(dest="cmd", required=True)

    p = sub.add_parser("detect", help="定位数据目录")
    p.set_defaults(func=cmd_detect)

    p = sub.add_parser("keys", help="提取数据库密钥")
    p.add_argument("--force", action="store_true")
    p.set_defaults(func=cmd_keys)

    p = sub.add_parser("decrypt", help="解密数据库")
    p.add_argument("--force", action="store_true", help="重新解密（微信有新消息后建议用）")
    p.set_defaults(func=cmd_decrypt)

    p = sub.add_parser("groups", help="列出群聊")
    p.add_argument("--like", help="按名称关键词过滤")
    p.add_argument("--limit", type=int, default=50)
    p.set_defaults(func=cmd_groups)

    p = sub.add_parser("read", help="读取消息")
    p.add_argument("--group", action="append", help="群名或 xxx@chatroom，可多次")
    p.add_argument("--all", action="store_true", help="读取全部群（慢）")
    p.add_argument("--start", help="起始日期 YYYY-MM-DD [HH:MM]")
    p.add_argument("--end", help="结束日期（含当天）")
    p.add_argument("--days", type=int, help="最近 N 天（默认 7）")
    p.add_argument("--limit", type=int, help="每群最多取最后 N 条")
    p.add_argument("--format", choices=["md", "csv", "json", "txt"], default="md")
    p.add_argument("-o", "--out", help="输出文件路径")
    p.set_defaults(func=cmd_read)

    args = ap.parse_args()
    try:
        return args.func(args)
    except SystemExit as e:
        msg = e.code
        if isinstance(msg, str):
            log(msg)
            return 1
        return msg or 0


if __name__ == "__main__":
    sys.exit(main())
