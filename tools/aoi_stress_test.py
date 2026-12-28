#!/usr/bin/env python3
"""
AOI_NEAREST 千人同屏原型压测机器人脚本
用法示例：
    pip install websockets
    python tools/aoi_stress_test.py --bots 60 --duration 15 --radius 40 --hz 10
    python tools/aoi_stress_test.py --url ws://127.0.0.1:8081/OnlineServer/websocket/MatchWebSocket --cid 1 --bots 120 --duration 20
"""

import argparse
import asyncio
import json
import math
import random
import time

try:
    import websockets
except ImportError:
    raise SystemExit("缺少依赖 websockets，请先执行: pip install websockets")


class Stats:
    def __init__(self) -> None:
        self.connected = 0
        self.errors = 0
        self.packets_in = 0
        self.bytes_in = 0
        self.enter_cnt = 0
        self.update_cnt = 0
        self.leave_cnt = 0
        self.max_visible = 0
        self.visible_by_uid: dict[int, int] = {}

    def record_visible(self, uid: int, count: int) -> None:
        self.visible_by_uid[uid] = count
        if count > self.max_visible:
            self.max_visible = count


async def run_bot(
    uid: int,
    url: str,
    cid: int,
    radius: float,
    hz: float,
    duration: float,
    start_delay: float,
    stats: Stats,
    stop_event: asyncio.Event,
) -> None:
    if start_delay > 0:
        await asyncio.sleep(start_delay)
    angle = random.uniform(0, math.tau)
    dist = math.sqrt(random.random()) * radius
    px = math.cos(angle) * dist
    pz = math.sin(angle) * dist
    ry = random.uniform(0, 360)
    speed = random.uniform(3.0, 6.0)
    interval = 1.0 / max(1.0, hz)
    visible: set[int] = set()

    try:
        async with websockets.connect(url, ping_interval=None, max_size=2**20) as ws:
            stats.connected += 1
            create_msg = {
                "msg_type": 0,
                "sync_mode": "aoi_nearest",
                "cid": cid,
                "uid": uid,
                "pos_x": round(px, 2),
                "pos_y": 0.0,
                "pos_z": round(pz, 2),
                "rot_x": 0.0,
                "rot_y": round(ry, 1),
                "rot_z": 0.0,
                "velocity": "0.00,0.00,0.00",
                "timestamp": int(time.time() * 1000),
                "user_info": {"uid": uid, "name": f"Bot_{uid}"},
            }
            await ws.send(json.dumps(create_msg))

            async def receiver() -> None:
                async for raw in ws:
                    stats.packets_in += 1
                    stats.bytes_in += len(raw.encode("utf-8")) if isinstance(raw, str) else len(raw)
                    try:
                        data = json.loads(raw)
                    except json.JSONDecodeError:
                        continue
                    if data.get("msg_type") != 10:
                        continue
                    for item in data.get("e", ()):
                        if item:
                            visible.add(item[0])
                            stats.enter_cnt += 1
                    for _ in data.get("u", ()):
                        stats.update_cnt += 1
                    for left_uid in data.get("l", ()):
                        visible.discard(left_uid)
                        stats.leave_cnt += 1
                    stats.record_visible(uid, len(visible))

            async def sender() -> None:
                nonlocal px, pz, ry
                end_time = time.monotonic() + duration
                while not stop_event.is_set() and time.monotonic() < end_time:
                    ry = (ry + random.uniform(-25, 25)) % 360
                    rad = math.radians(ry)
                    vx = math.sin(rad) * speed
                    vz = math.cos(rad) * speed
                    px += vx * interval
                    pz += vz * interval
                    cur_r = math.hypot(px, pz)
                    if cur_r > radius:
                        px *= radius / cur_r
                        pz *= radius / cur_r
                        ry = (ry + 180) % 360
                    state_msg = {
                        "msg_type": 1,
                        "cid": cid,
                        "uid": uid,
                        "pos_x": round(px, 2),
                        "pos_y": 0.0,
                        "pos_z": round(pz, 2),
                        "rot_x": 0.0,
                        "rot_y": round(ry, 1),
                        "rot_z": 0.0,
                        "velocity": f"{vx:.2f},0.00,{vz:.2f}",
                        "timestamp": int(time.time() * 1000),
                    }
                    await ws.send(json.dumps(state_msg))
                    await asyncio.sleep(interval)

                await ws.send(json.dumps({"msg_type": 2, "cid": cid, "uid": uid}))

            recv_task = asyncio.create_task(receiver())
            send_task = asyncio.create_task(sender())
            await send_task
            await asyncio.sleep(0.2)
            recv_task.cancel()
            try:
                await recv_task
            except asyncio.CancelledError:
                pass
    except Exception as exc:
        stats.errors += 1
        if stats.errors <= 5:
            print(f"[Bot {uid}] error: {exc}")
    finally:
        stats.visible_by_uid.pop(uid, None)


async def reporter(stats: Stats, duration: float, stop_event: asyncio.Event) -> None:
    t0 = time.monotonic()
    last_bytes = 0
    last_pkts = 0
    while not stop_event.is_set() and (time.monotonic() - t0) < duration:
        await asyncio.sleep(2.0)
        elapsed = max(0.001, time.monotonic() - t0)
        vals = list(stats.visible_by_uid.values())
        avg_vis = (sum(vals) / len(vals)) if vals else 0.0
        cur_max = max(vals) if vals else 0
        delta_kb = (stats.bytes_in - last_bytes) / 1024.0 / 2.0
        delta_pps = (stats.packets_in - last_pkts) / 2.0
        last_bytes = stats.bytes_in
        last_pkts = stats.packets_in
        print(
            f"[{elapsed:5.1f}s] bots={len(vals)} err={stats.errors} | "
            f"visible avg={avg_vis:.1f} curMax={cur_max} peak={stats.max_visible} | "
            f"in={delta_pps:.0f} pkt/s ({delta_kb:.1f} KB/s) | "
            f"e={stats.enter_cnt} u={stats.update_cnt} l={stats.leave_cnt}"
        )


async def main() -> None:
    parser = argparse.ArgumentParser(description="AOI_NEAREST 压测脚本")
    parser.add_argument(
        "--url",
        default="ws://127.0.0.1:8081/OnlineServer/websocket/MatchWebSocket",
        help="MatchWebSocket 地址",
    )
    parser.add_argument("--cid", type=int, default=999, help="测试场次 ID")
    parser.add_argument("--bots", type=int, default=60, help="并发机器人数量")
    parser.add_argument("--duration", type=float, default=15.0, help="运行秒数")
    parser.add_argument("--radius", type=float, default=40.0, help="随机活动半径（米）")
    parser.add_argument("--hz", type=float, default=10.0, help="单机器人上报频率 Hz")
    parser.add_argument("--base-uid", type=int, default=100000, help="起始测试 uid")
    parser.add_argument("--ramp", type=float, default=3.0, help="错峰建连时长（秒），避免瞬时连接风暴")
    args = parser.parse_args()

    stats = Stats()
    stop_event = asyncio.Event()
    print(
        f"启动压测: url={args.url} cid={args.cid} bots={args.bots} "
        f"duration={args.duration}s radius={args.radius}m hz={args.hz} ramp={args.ramp}s"
    )
    rep = asyncio.create_task(reporter(stats, args.duration + args.ramp + 1.0, stop_event))
    tasks = [
        asyncio.create_task(
            run_bot(
                args.base_uid + i,
                args.url,
                args.cid,
                args.radius,
                args.hz,
                args.duration,
                (i / max(1, args.bots)) * max(0.0, args.ramp),
                stats,
                stop_event,
            )
        )
        for i in range(args.bots)
    ]
    await asyncio.gather(*tasks)
    stop_event.set()
    await rep

    avg_kb = (stats.bytes_in / 1024.0) / max(1.0, args.duration)
    print(
        f"完成: connected={stats.connected} errors={stats.errors} "
        f"peak_visible={stats.max_visible} (期望 <= 32 迟滞上限) | "
        f"total_pkts={stats.packets_in} avg_downlink={avg_kb:.1f} KB/s"
    )


if __name__ == "__main__":
    asyncio.run(main())
