#!/usr/bin/env python
# -*- coding: utf-8 -*-
"""微信私聊 → Obsidian 人物卡（速记版）

纯本机运行：读取当前电脑已登录的本人微信私聊记录，按联系频率分 5 档，
在 Obsidian 库的 01_关系库/人物/人物速记/ 下生成每人的一张人物卡。

用法：
    python make_cards.py --vault "..\\..\\vaults\\四象限工作台"
    python make_cards.py --vault "..\\..\\vaults\\四象限工作台" --limit 10
    python make_cards.py --vault "..\\..\\vaults\\四象限工作台" --min-messages 20
"""
import argparse
import os
import re
import sys
from datetime import datetime

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import wxread as W  # noqa: E402

SELF = "我"
SYSTEM_NAMES = {
    "微信团队", "微信支付", "服务通知", "订阅号", "文件传输助手",
    "QQ邮箱提醒", "微信运动", "微信收款助手", "微信通讯录", "新的朋友",
}
TIERS = [
    (1000, "01 核心（1000+）"),
    (200, "02 常聊（200-999）"),
    (50, "03 熟悉（50-199）"),
    (10, "04 认识（10-49）"),
    (1, "05 一面之缘（1-9）"),
]
REL_TAGS = [("HR", "HR"), ("人事", "HR"), ("招聘", "HR"), ("制片", "制片"),
            ("导演", "导演"), ("剪辑", "剪辑"), ("老师", "老师"),
            ("学长", "校友"), ("学姐", "校友"), ("同学", "同学"),
            ("老板", "老板"), ("经理", "经理"), ("总监", "总监"),
            ("客服", "客服"), ("运营", "运营"), ("设计", "设计")]


def safe(name: str) -> str:
    name = re.sub(r'[\\/:*?"<>|]', "_", name).strip().strip(".")
    return name[:55] or "未命名"


def clean(m, width=90):
    if m["type"] != "文本":
        return None
    s = re.sub(r"\s+", " ", m["text"]).strip()
    if not s or s.startswith("<"):
        return None
    if re.search(r"我通过了你的朋友验证请求|以上是打招呼|现在我们可以开始聊天了|你已添加了", s):
        return None
    return s[:width] + "…" if len(s) > width else s


def trunc(s, n=26):
    s = s.replace("「", "").replace("」", "")
    return s[:n] + "…" if len(s) > n else s


def measure(msgs):
    texts = [m for m in msgs if m["type"] == "文本"]
    voice = sum(1 for m in msgs if m["type"] == "语音")
    me = sum(1 for m in msgs if m["sender"] == SELF)
    ta = len(msgs) - me
    sess, ta_first, prev = 1, 0, msgs[0]["ts"]
    for m in msgs:
        if m["ts"] - prev > 6 * 3600:
            sess += 1
            if m["sender"] != SELF:
                ta_first += 1
        prev = m["ts"]
    ta_lens = [len(re.sub(r"\s+", "", m["text"])) for m in texts if m["sender"] != SELF]
    night = sum(1 for m in msgs if datetime.fromtimestamp(m["ts"]).hour in (0, 1, 2, 3, 4, 5))
    blob = " ".join(m["text"] for m in texts)
    work = len(re.findall(r"公司|老板|项目|客户|工资|上班|加班|合同|单子|报价|平台|产品|业务|面试|招聘|离职|跳槽|同事|领导|部门|甲方|接单", blob))
    money = len(re.findall(r"钱|赚|亏|价|贵|便宜|收入|回本|成本|结算|付款", blob))
    life = len(re.findall(r"吃|喝|玩|游戏|电影|旅游|健身|球|咖啡|奶茶|酒|生日|露营|滑雪|猫|狗", blob))
    emotion = len(re.findall(r"累|烦|难受|开心|郁闷|焦虑|崩溃|无语|救命|想死", blob))
    total = max(1, work + money + life + emotion)
    return {
        "n": len(msgs), "text": len(texts),
        "voice_r": voice / max(1, len(msgs)),
        "ta_r": ta / max(1, len(msgs)),
        "ta_first_r": ta_first / max(1, sess),
        "night_r": night / max(1, len(msgs)),
        "ta_avg_len": (sum(ta_lens) / len(ta_lens)) if ta_lens else 0,
        "work": work / total, "money": money / total, "life": life / total, "emotion": emotion / total,
        "span_d": round((msgs[-1]["ts"] - msgs[0]["ts"]) / 86400),
    }


def recent_days(msgs, days=3):
    byday = {}
    for m in msgs:
        s = clean(m, 60)
        if s:
            byday.setdefault(m["time"][5:10], []).append((m["sender"], s))
    out = []
    for d in list(byday)[-days:]:
        items = byday[d][-3:]
        ta = [s for who, s in items if who != SELF]
        me = [s for who, s in items if who == SELF]
        parts = []
        if ta:
            parts.append("他说「" + "」「".join(trunc(x) for x in ta[:2]) + "」")
        if me:
            parts.append("你回「" + "」「".join(trunc(x) for x in me[:2]) + "」")
        if parts:
            out.append(f"- **{d}**：" + "；".join(parts))
    return out


def prefs(msgs):
    pat = re.compile(r"喜欢|爱吃|爱喝|讨厌|忌口|过敏|生日|养了|我家|猫|狗|健身|跑步|打球|咖啡|奶茶|喝酒|抽烟|追剧|看电影|旅游|滑雪|露营|摄影|手办|二次元|游戏")
    out, seen = [], set()
    for m in reversed(msgs):
        if m["sender"] == SELF or m["type"] != "文本":
            continue
        s = clean(m, 60)
        if not s or len(s) < 4 or not pat.search(s) or s.startswith("["):
            continue
        if s[:14] in seen:
            continue
        seen.add(s[:14])
        out.append(f"- {m['time'][5:10]}：他说「{trunc(s, 30)}」")
        if len(out) >= 3:
            break
    return list(reversed(out))


def style_line(v):
    bits = []
    if v["voice_r"] >= .1:
        bits.append(f"语音占 {int(v['voice_r'] * 100)}%")
    if v["night_r"] >= .08:
        bits.append("深夜常在线")
    if v["ta_avg_len"] >= 20:
        bits.append("说话偏长")
    elif v["ta_avg_len"] <= 8:
        bits.append("回复偏短")
    if v["ta_first_r"] >= .6:
        bits.append("常主动开话题")
    return "、".join(bits) or "文字沟通为主"


def role_of(v):
    if v["work"] >= .45 or v["money"] >= .45:
        return "工作/商业关系"
    if v["life"] >= .35:
        return "生活圈朋友"
    if v["n"] >= 200:
        return "熟人"
    return "泛联系"


def judgment(v, role):
    social = "高" if (v["voice_r"] >= .15 or v["night_r"] >= .1 or v["life"] >= .3 or v["ta_avg_len"] >= 15) else ("低" if v["ta_avg_len"] <= 8 else "中")
    agency = "高" if (v["ta_first_r"] >= .6 and v["ta_avg_len"] >= 15) else ("低" if (v["ta_r"] < .4 and v["ta_avg_len"] < 10) else "中")
    return social, agency


def asks(v):
    blob = " ".join(m["text"] for m in v["_msgs"][-80:] if m["type"] == "文本")
    q = []
    if re.search(r"工作|上班|工资|跳槽|离职|面试|老板|公司", blob):
        q.append('"工作那边后来定了吗？"')
    if re.search(r"项目|单子|客户|甲方|报价|合同|平台|API", blob):
        q.append('"上次说的那个项目/单子，后来推进到哪了？"')
    if re.search(r"游戏|吃|喝|玩|旅游|电影|健身|球", blob):
        q.append('"最近还玩 / 去那个吗？"')
    if not q:
        q.append('"最近怎么样？上次说的事有后续吗？"' if v["n"] >= 30 else '"最近忙啥呢？"')
    if len(q) == 1:
        q.append('"改天有空出来坐坐？"' if v["n"] >= 100 else '"有需要随时找我。"')
    return q[:2]


def notes(v, rel):
    out = []
    if any(k in rel for k in ("商业", "工作", "客户")):
        out.append("先把价格和交付说清楚，别只谈感情。")
    if "朋友" in rel:
        out.append("私事别外传，对方很在意这个。")
    if v["n"] < 15:
        out.append("往来少，别投入太多，有事再找。")
    if v["night_r"] >= .15:
        out.append("常深夜在线，白天不一定回。")
    return out or ["关系还浅，先维持。"]


def build_card(name, msgs, v, rel):
    social, agency = judgment(v, rel)
    oneline = f"{rel}，{style_line(v)}。"
    first = ""
    for m in msgs:
        s = clean(m, 40)
        if s:
            first = f"{m['time'][:7]} 因为「{trunc(s, 24)}」聊起来"
            break
    ident = "、".join(t for t in {lab for key, lab in REL_TAGS if key in name})
    rec = recent_days(msgs)
    pf = prefs(msgs)
    lines = [
        "---", f"title: {name}", f"wechat_remark: {name}", "gender: \"\"", "age: \"\"",
        "city: \"\"", "phone: \"\"", "company: \"\"", "role: \"\"",
        "source: \"微信私聊\"", "friction_stage: 仅认识", "status: 自然保留",
        f"last_contact: \"{msgs[-1]['time'][:10]}\"", f"msg_count: {v['n']}",
        "tags:", "  - 人物", "  - 速记", "---", "",
        f"# {name}", "",
        f"**一句话**：{oneline}", "",
        f"**识人**：社交{social} · 能动性{agency} · {rel}", "",
        "## 是谁", "",
        f"- {first or '最早只有图片/语音，没有可引用的话'}。",
        f"- {('身份线索：' + ident + '；') if ident else ''}{v['n']} 条消息，跨 {v['span_d']} 天，最近 {msgs[-1]['time'][:10]}。",
        f"- {'主要聊工作、项目和钱' if (v['work'] >= .4 or v['money'] >= .4) else ('主要聊生活、吃喝和玩' if v['life'] >= .35 else '工作生活都聊')}。",
        "",
        "## 最近聊过什么", "",
    ] + (rec or ["- 最近没有文字往来。"]) + ["", "## 喜好 / 习惯", ""] + (pf or ["- 暂未看出明确偏好。"]) + [f"- {style_line(v)}。", "", "## 下次可以这样开口", ""]
    lines += [f"{i+1}. {q}" for i, q in enumerate(asks(v))] + ["", "## 注意", ""] + [f"- {x}" for x in notes(v, rel)] + [""]
    return "\n".join(lines)


def main():
    ap = argparse.ArgumentParser(description="微信私聊 → Obsidian 人物卡")
    ap.add_argument("--vault", default="", help="Obsidian 库根目录（默认自动找 ../../vaults/四象限工作台）")
    ap.add_argument("--limit", type=int, default=0, help="只处理前 N 人（测试用，0=全部）")
    ap.add_argument("--min-messages", type=int, default=1, help="只生成消息数 ≥ N 的联系人（默认 1）")
    args = ap.parse_args()

    vault = args.vault or os.path.normpath(os.path.join(HERE, "..", "..", "vaults", "四象限工作台"))
    if not os.path.isdir(vault):
        raise SystemExit(f"[!] 找不到 Obsidian 库：{vault}\n    先用 scripts\\setup.ps1 初始化主库，或用 --vault 指定。")
    out_root = os.path.join(vault, "01_关系库", "人物", "人物速记")
    os.makedirs(out_root, exist_ok=True)

    print("[*] 准备读取本机微信（必须已登录电脑版微信）...", flush=True)
    db, wxid = W.detect_db_dir(None)
    W.prepare(db)
    W.SELF_WXID = wxid
    contacts = W.load_contacts()
    now = int(datetime.now().timestamp()) + 1

    # 统计私聊
    table2user = {W.table_name(u): u for u in contacts}
    rows = {}
    for dbp in W.msg_dbs():
        try:
            c = W.raw_conn(dbp)
        except Exception:
            continue
        try:
            tabs = [W.to_str(r[0]) for r in c.execute("SELECT name FROM sqlite_master WHERE type='table' AND name LIKE 'Msg_%'")]
        except Exception:
            c.close(); continue
        for t in tabs:
            u = table2user.get(t)
            if not u or u.endswith("@chatroom"):
                continue
            try:
                n, mn, mx = c.execute(f'SELECT COUNT(*), MIN(create_time), MAX(create_time) FROM "{t}"').fetchone()
            except Exception:
                continue
            if not n:
                continue
            n, mn, mx = int(n), int(W.to_str(mn) or 0), int(W.to_str(mx) or 0)
            old = rows.get(u)
            if not old:
                rows[u] = [n, mn, mx]
            else:
                old[0] += n; old[1] = min(old[1], mn); old[2] = max(old[2], mx)
        c.close()

    people = []
    for u, (n, mn, mx) in rows.items():
        name = contacts.get(u) or u
        if name in SYSTEM_NAMES or name.startswith("gh_") or re.search(r"(小助手|机器人)$", name):
            continue
        if n < args.min_messages:
            continue
        people.append((n, mx, u, name))
    people.sort(key=lambda x: (-x[0], -x[1]))
    if args.limit:
        people = people[:args.limit]
    print(f"[*] 私聊联系人 {len(rows)} 个，本次处理 {len(people)} 个", flush=True)

    made = skipped = 0
    seen = {}
    for n, mx, u, name in people:
        base = safe(name)
        fname = base if base not in seen else f"{base}（{u[-4:]}）"
        seen[base] = 1
        msgs = W.read_group(u, 0, now, contacts, self_name=SELF)
        if not msgs:
            skipped += 1; continue
        v = measure(msgs); v["_msgs"] = msgs
        rel = role_of(v)
        folder = next(label for lo, label in TIERS if v["n"] >= lo)
        os.makedirs(os.path.join(out_root, folder), exist_ok=True)
        path = os.path.join(out_root, folder, fname + ".md")
        open(path, "w", encoding="utf-8").write(build_card(name, msgs, v, rel))
        made += 1
        if made % 50 == 0:
            print(f"  已生成 {made} 张...", flush=True)

    readme = os.path.join(out_root, "00 说明.md")
    if not os.path.exists(readme):
        open(readme, "w", encoding="utf-8").write(
            "# 人物速记\n\n本目录由 `tools/wechat_cards` 根据本机微信私聊记录生成，按联系频率分 5 档：\n\n"
            "- 01 核心（1000+）\n- 02 常聊（200-999）\n- 03 熟悉（50-199）\n- 04 认识（10-49）\n- 05 一面之缘（1-9）\n\n"
            "每张卡为速记版（一句话 / 识人 / 是谁 / 最近聊过什么 / 喜好习惯 / 下次开口 / 注意）。\n"
            "需要完整画像时，可复制 `../系统与归档/模板/TPL_人物卡.md` 手动补全。\n")
    print(f"[✓] 完成：生成 {made} 张，跳过 {skipped} 张。\n    -> {out_root}", flush=True)


if __name__ == "__main__":
    main()
