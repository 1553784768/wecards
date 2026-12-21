# -*- coding: utf-8 -*-
"""从本机已登录微信生成 wx-archive 可读的纯文本归档（只写 md + _index.json）。

输出：<包根目录>\\Wechat text\\聊天记录_YYYYMMDD\\{_index.json, 单聊\\*.md, 群聊\\*.md}
之后即可用 tools\\wx-archive.cmd doctor / sessions / timeline 等命令只读检索。

广告群过滤：在 tools\\ad_groups.txt 里一行写一个群名（完全匹配），不写则导出全部群。
"""
import json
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
    return re.sub(r'[\\/:*?"<>|]', '_', name).strip().strip('.')[:55] or '未命名'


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
    AD_GROUPS = load_ad_groups()
    SYSTEM_SPECIAL = {
        'notifymessage', 'fmessage', 'medianote', 'floatbottle', 'newsapp', 'filehelper',
        'weibo', 'qqmail', 'tmessage', 'qmessages', 'officialaccounts', 'notification_messages',
        'mphelper', 'lbsapp', 'shakeapp', 'facebookapp', 'blogapp', 'twitterapp',
        'voicevoipapp', 'voipapp', 'cardpackage', 'exmail_tool', 'weixin',
    }
    db, wxid = W.detect_db_dir(None)
    W.prepare(db)
    W.SELF_WXID = wxid
    contacts = W.load_contacts()
    cc = sqlite3.connect(os.path.join(W.PLAIN_DIR, 'contact', 'contact.db'))
    meta = {u: (lt, flag) for u, lt, flag in cc.execute("select username, local_type, flag from contact")}

    t2u = {W.table_name(u): u for u in contacts}
    srcs = [u for u in contacts if u in t2u.values()]
    # 仅保留真正有消息表的会话
    have = set()
    for dbp in W.msg_dbs():
        c = W.raw_conn(dbp)
        for (t,) in c.execute("select name from sqlite_master where type='table' and name like 'Msg_%'"):
            u = t2u.get(W.to_str(t))
            if u:
                have.add(u)
        c.close()

    day = datetime.now().strftime('%Y%m%d')
    out_dir = os.path.join(ROOT, 'Wechat text', f'聊天记录_{day}')
    pdir, gdir = os.path.join(out_dir, '单聊'), os.path.join(out_dir, '群聊')
    os.makedirs(pdir, exist_ok=True)
    os.makedirs(gdir, exist_ok=True)

    now = int(time.time()) + 1
    items, used = [], set()
    for u in sorted(have):
        lt, flag = meta.get(u, (0, 0))
        name = (contacts.get(u) or u).strip()
        if u.endswith('@chatroom'):
            if name in AD_GROUPS:
                continue
            cat, kind = '群聊', 'group'
        elif u.startswith('gh_') or u in SYSTEM_SPECIAL or u.endswith(('@openim', '@weclaw')):
            continue
        elif lt in (1, 5):
            cat, kind = '单聊', 'private'
        else:
            continue
        try:
            msgs = W.read_group(u, 0, now, contacts, self_name='我')
        except Exception as e:
            print('  [ERR]', name, e)
            continue
        if not msgs:
            continue
        fn = safe(name)
        base, n = fn, 1
        while (cat, base.lower()) in used:
            n += 1
            base = f'{fn}_{n}'
        used.add((cat, base.lower()))
        rel = f'{cat}/{base}.md'
        lines = ['---', f'title: {name}', f'chat_type: {kind}', f'message_count: {len(msgs)}', '---', '']
        for m in msgs:
            text = (m['text'] or '').replace('\r', ' ').replace('\n', ' ').strip() or ' '
            lines.append(f'**[{m["time"]}] {m["sender"]}**: {text}')
        open(os.path.join(out_dir, rel.replace('/', os.sep)), 'w', encoding='utf-8').write('\n'.join(lines) + '\n')
        summary = ''
        for m in reversed(msgs):
            t = (m['text'] or '').strip()
            if t and m['sender'] not in ('系统',):
                summary = t[:80]; break
        items.append({'cat': cat, 'file': rel, 'title': name, 'user': u, 'count': len(msgs),
                      'first': msgs[0]['ts'], 'last': msgs[-1]['ts'], 'summary': summary})
        print(f'  [OK] {cat} {name}: {len(msgs)}')

    items.sort(key=lambda x: -x['last'])
    json.dump(items, open(os.path.join(out_dir, '_index.json'), 'w', encoding='utf-8'), ensure_ascii=False, indent=1)
    print(f'DONE {out_dir} chats={len(items)} msgs={sum(i["count"] for i in items)}')


if __name__ == '__main__':
    main()
