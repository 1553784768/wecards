# -*- coding: utf-8 -*-
"""从本机已登录微信导出「全部好友通讯录 + 非广告群聊完整记录」到 Obsidian 库（纯本地）。

用法：
    python tools\\export_all.py
    python tools\\export_all.py --vault "vaults\\四象限工作台" --out "导出"

广告群过滤：在 tools\\ad_groups.txt 里一行写一个群名（完全匹配），不写则导出全部群。
"""
import argparse
import csv
import os
import re
import sqlite3
import sys
import time
from datetime import datetime

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(HERE)
sys.path.insert(0, os.path.join(HERE, 'wechat_cards'))
import wxread as W  # noqa: E402


def safe(name):
    return re.sub(r'[\\/:*?"<>|]', '_', name).strip().strip('.')[:60] or '未命名'


def load_ad_groups():
    p = os.path.join(HERE, 'ad_groups.txt')
    if not os.path.isfile(p):
        return set()
    out = set()
    for line in open(p, encoding='utf-8-sig'):
        s = line.strip()
        if s and not s.startswith('#'):
            out.add(s)
    return out


def main():
    ap = argparse.ArgumentParser(description='微信好友通讯录 + 群聊记录导出到 Obsidian')
    ap.add_argument('--vault', default=os.path.join(ROOT, 'vaults', '四象限工作台'))
    ap.add_argument('--out', default=os.path.join(ROOT, '导出'))
    args = ap.parse_args()
    VAULT, OUT_CSV = args.vault, args.out
    PERSON_MD = os.path.join(VAULT, '01_关系库', '人物', '通讯录总表.md')
    GROUP_DIR = os.path.join(VAULT, '01_关系库', '群聊记录')
    INDEX_MD = os.path.join(GROUP_DIR, '00 群聊总索引.md')
    AD_GROUPS = load_ad_groups()
    if not os.path.isdir(VAULT):
        raise SystemExit(f'[!] 找不到 Obsidian 库：{VAULT}\n    先运行 scripts\\setup.ps1 初始化，或用 --vault 指定。')

    SYSTEM_SPECIAL = {
        'notifymessage', 'fmessage', 'medianote', 'floatbottle', 'newsapp', 'filehelper',
        'weibo', 'qqmail', 'tmessage', 'qmessages', 'officialaccounts', 'notification_messages',
        'mphelper', 'lbsapp', 'shakeapp', 'facebookapp', 'blogapp', 'twitterapp',
        'voicevoipapp', 'voipapp', 'cardpackage', 'exmail_tool', 'weixin',
    }
    SPECIAL_SUFFIX = ('@chatroom', '@openim', '@weclaw', '@im.chatroom', '@stranger')

    db, wxid = W.detect_db_dir(None)
    W.prepare(db)
    W.SELF_WXID = wxid
    contacts = W.load_contacts()
    cc = sqlite3.connect(os.path.join(W.PLAIN_DIR, 'contact', 'contact.db'))
    rows = cc.execute(
        'select username, local_type, flag, alias, remark, nick_name, description from contact').fetchall()

    friends, others, officials = [], [], []
    for u, lt, flag, alias, remark, nick, desc in rows:
        name = (remark or '').strip() or (nick or '').strip() or u
        if u.endswith('@chatroom'):
            continue
        if u.startswith('gh_'):
            officials.append((u, name, alias))
        elif u in SYSTEM_SPECIAL or u.endswith(SPECIAL_SUFFIX) or lt in (5, 6):
            continue
        elif lt == 1:
            friends.append((u, name, alias or '', remark or '', nick or ''))
        elif lt == 3:
            others.append((u, name, alias or '', remark or '', nick or ''))
    print(f'好友 {len(friends)} / 群成员陌生人 {len(others)} / 公众号 {len(officials)}')

    os.makedirs(OUT_CSV, exist_ok=True)
    os.makedirs(GROUP_DIR, exist_ok=True)

    with open(os.path.join(OUT_CSV, '好友通讯录.csv'), 'w', newline='', encoding='utf-8-sig') as f:
        w = csv.writer(f)
        w.writerow(['备注', '昵称', '微信号', 'wxid'])
        for u, name, alias, remark, nick in sorted(friends, key=lambda x: x[1]):
            w.writerow([remark.strip(), nick.strip(), alias, u])
    with open(os.path.join(OUT_CSV, '全部联系人.csv'), 'w', newline='', encoding='utf-8-sig') as f:
        w = csv.writer(f)
        w.writerow(['关系', '备注', '昵称', '微信号', 'wxid'])
        for u, name, alias, remark, nick in sorted(friends, key=lambda x: x[1]):
            w.writerow(['好友', remark.strip(), nick.strip(), alias, u])
        for u, name, alias, remark, nick in sorted(others, key=lambda x: x[1]):
            w.writerow(['非好友/群成员', remark.strip(), nick.strip(), alias, u])
        for u, name, alias in sorted(officials, key=lambda x: x[1]):
            w.writerow(['公众号', '', name, alias, u])

    lines = ['---', 'title: 通讯录总表', 'tags:', '  - 通讯录', '---', '',
             '# 微信通讯录总表', '',
             f'> 生成时间：{datetime.now():%Y-%m-%d %H:%M} · 来源：本机已登录微信',
             f'> 好友 **{len(friends)}** 人（另有 非好友/群成员 {len(others)} 人、公众号 {len(officials)} 个未逐条列出，见 CSV）', '',
             '| # | 备注 | 昵称 | 微信号 |', '|---:|---|---|---|']
    for i, (u, name, alias, remark, nick) in enumerate(sorted(friends, key=lambda x: x[1]), 1):
        cell = lambda s: (s or '').replace('|', '\\|').replace('\n', ' ')
        lines.append(f'| {i} | {cell(remark.strip())} | {cell(nick.strip())} | {cell(alias)} |')
    os.makedirs(os.path.dirname(PERSON_MD), exist_ok=True)
    open(PERSON_MD, 'w', encoding='utf-8').write('\n'.join(lines) + '\n')

    t2u = {W.table_name(u): u for u in contacts}
    gmeta = {}
    for dbp in W.msg_dbs():
        c = W.raw_conn(dbp)
        for (t,) in c.execute("select name from sqlite_master where type='table' and name like 'Msg_%'"):
            u = t2u.get(W.to_str(t))
            if not u or not u.endswith('@chatroom'):
                continue
            try:
                n, mn, mx = c.execute('SELECT COUNT(*), MIN(create_time), MAX(create_time) FROM "%s"' % W.to_str(t)).fetchone()
            except Exception:
                continue
            if n:
                n = int(n); mx = int(W.to_str(mx)); mn = int(W.to_str(mn))
                o = gmeta.setdefault(u, [0, mn, mx])
                o[0] += n; o[1] = min(o[1], mn); o[2] = max(o[2], mx)
        c.close()

    now = int(time.time()) + 1
    exported, skipped, total_msgs, index_rows = [], [], 0, []
    for u, (n, mn, mx) in sorted(gmeta.items(), key=lambda kv: -kv[1][0]):
        gname = contacts.get(u, u)
        if gname in AD_GROUPS:
            skipped.append((gname, n)); continue
        try:
            msgs = W.read_group(u, 0, now, contacts, self_name='我')
        except Exception as e:
            print('  [ERR]', gname, e); continue
        if not msgs:
            continue
        body = ['---', f'title: {gname}', 'tags:', '  - 群聊记录', f'msg_count: {len(msgs)}', '---', '',
                f'# {gname}', '',
                f'> {datetime.fromtimestamp(mn):%Y-%m-%d} ~ {datetime.fromtimestamp(mx):%Y-%m-%d} · 共 {len(msgs)} 条 · 来源：本机微信', '']
        cur = None
        for m in msgs:
            d = m['time'][:10]
            if d != cur:
                cur = d
                body.append(f'\n## {d}\n')
            text = (m['text'] or '').replace('\n', ' ').strip()
            body.append(f'- `{m["time"][11:16]}` **{m["sender"]}**：{text}')
        fn = safe(gname) + '.md'
        open(os.path.join(GROUP_DIR, fn), 'w', encoding='utf-8').write('\n'.join(body) + '\n')
        exported.append((gname, len(msgs)))
        total_msgs += len(msgs)
        index_rows.append((gname, len(msgs), datetime.fromtimestamp(mn).strftime('%Y-%m-%d'), datetime.fromtimestamp(mx).strftime('%Y-%m-%d')))
        print(f'  [OK] {gname}: {len(msgs)}')

    idx = ['---', 'title: 群聊总索引', 'tags:', '  - 群聊记录', '---', '', '# 群聊总索引', '',
           f'> 生成时间：{datetime.now():%Y-%m-%d %H:%M} · 已导出 **{len(exported)}** 个群 / {total_msgs} 条消息',
           f'> 已过滤广告/福利/推广群 {len(skipped)} 个（见文末）', '',
           '| 群名 | 消息数 | 最早 | 最近 |', '|---|---:|---|---|']
    for gname, n, a, b in index_rows:
        idx.append(f'| [[{gname}]] | {n} | {a} | {b} |')
    idx += ['', '## 已过滤的广告/推广群（不导出）', '']
    for gname, n in skipped:
        idx.append(f'- {gname}（{n} 条）')
    open(INDEX_MD, 'w', encoding='utf-8').write('\n'.join(idx) + '\n')
    print(f'DONE groups={len(exported)} msgs={total_msgs} skipped={len(skipped)}')


if __name__ == '__main__':
    main()
