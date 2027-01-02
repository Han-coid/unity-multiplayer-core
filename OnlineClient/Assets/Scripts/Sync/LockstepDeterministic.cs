using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 跨平台确定性定点数（毫单位整数定标，Scale = 1000 表示 1.0 米）：
/// 严禁在帧同步逻辑层使用原生 float 运算，避免 x64 / ARM / WebGL 浮点舍入差异引起 Desync。
/// </summary>
public readonly struct FixedInt : IComparable<FixedInt>, IEquatable<FixedInt> {
    public const int Scale = 1000;
    public readonly int Raw; // 实际值 = Raw / 1000.0

    public static readonly FixedInt Zero = new FixedInt(0);
    public static readonly FixedInt One = new FixedInt(Scale);

    public FixedInt(int rawMilli) {
        Raw = rawMilli;
    }

    public static FixedInt FromMilli(int rawMilli) => new FixedInt(rawMilli);
    public static FixedInt FromInt(int v) => new FixedInt(v * Scale);
    public static FixedInt FromFloat(float v) => new FixedInt((int)Math.Round(v * Scale));

    public float ToFloat() => Raw / (float)Scale;

    public static FixedInt operator +(FixedInt a, FixedInt b) => new FixedInt(a.Raw + b.Raw);
    public static FixedInt operator -(FixedInt a, FixedInt b) => new FixedInt(a.Raw - b.Raw);
    public static FixedInt operator -(FixedInt a) => new FixedInt(-a.Raw);
    public static FixedInt operator *(FixedInt a, FixedInt b) => new FixedInt((int)(((long)a.Raw * b.Raw) / Scale));
    public static FixedInt operator /(FixedInt a, FixedInt b) => b.Raw == 0 ? Zero : new FixedInt((int)(((long)a.Raw * Scale) / b.Raw));

    public static bool operator <(FixedInt a, FixedInt b) => a.Raw < b.Raw;
    public static bool operator >(FixedInt a, FixedInt b) => a.Raw > b.Raw;
    public static bool operator <=(FixedInt a, FixedInt b) => a.Raw <= b.Raw;
    public static bool operator >=(FixedInt a, FixedInt b) => a.Raw >= b.Raw;
    public static bool operator ==(FixedInt a, FixedInt b) => a.Raw == b.Raw;
    public static bool operator !=(FixedInt a, FixedInt b) => a.Raw != b.Raw;

    public static FixedInt Abs(FixedInt v) => new FixedInt(v.Raw < 0 ? -v.Raw : v.Raw);

    public static FixedInt Clamp(FixedInt v, FixedInt min, FixedInt max) {
        if (v.Raw < min.Raw) return min;
        if (v.Raw > max.Raw) return max;
        return v;
    }

    /// <summary>
    /// 纯整数牛顿迭代平方根（跨平台 100% 确定性）。
    /// </summary>
    public static FixedInt Sqrt(FixedInt v) {
        if (v.Raw <= 0) return Zero;
        long scaled = (long)v.Raw * Scale;
        long x = scaled;
        long y = (x + 1) >> 1;
        while (y < x) {
            x = y;
            y = (x + scaled / x) >> 1;
        }
        return new FixedInt((int)x);
    }

    public int CompareTo(FixedInt other) => Raw.CompareTo(other.Raw);
    public bool Equals(FixedInt other) => Raw == other.Raw;
    public override bool Equals(object obj) => obj is FixedInt f && Raw == f.Raw;
    public override int GetHashCode() => Raw;
    public override string ToString() => ToFloat().ToString("F3");
}

public readonly struct FixedVec2 {
    public readonly FixedInt X;
    public readonly FixedInt Z;

    public static readonly FixedVec2 Zero = new FixedVec2(FixedInt.Zero, FixedInt.Zero);

    public FixedVec2(FixedInt x, FixedInt z) {
        X = x;
        Z = z;
    }

    public long SqrMagnitudeRaw => (long)X.Raw * X.Raw + (long)Z.Raw * Z.Raw;

    public FixedVec2 Normalized() {
        long sqr = SqrMagnitudeRaw;
        if (sqr <= 0) return Zero;
        long root = IntSqrt(sqr);
        if (root <= 0) return Zero;
        return new FixedVec2(
            new FixedInt((int)((long)X.Raw * FixedInt.Scale / root)),
            new FixedInt((int)((long)Z.Raw * FixedInt.Scale / root))
        );
    }

    public Vector3 ToVector3(float y = 0.75f) => new Vector3(X.ToFloat(), y, Z.ToFloat());

    public static FixedVec2 operator +(FixedVec2 a, FixedVec2 b) => new FixedVec2(a.X + b.X, a.Z + b.Z);
    public static FixedVec2 operator -(FixedVec2 a, FixedVec2 b) => new FixedVec2(a.X - b.X, a.Z - b.Z);

    private static long IntSqrt(long n) {
        if (n <= 0) return 0;
        long x = n;
        long y = (x + 1) >> 1;
        while (y < x) {
            x = y;
            y = (x + n / x) >> 1;
        }
        return x;
    }
}

/// <summary>
/// 跨平台确定性伪随机数生成器（XorShift32），替代 UnityEngine.Random。
/// </summary>
public sealed class DeterministicRng {
    private uint _state;

    public DeterministicRng(int seed) {
        _state = seed == 0 ? 2463534242u : (uint)seed;
    }

    public uint NextUInt() {
        uint x = _state;
        x ^= x << 13;
        x ^= x >> 17;
        x ^= x << 5;
        _state = x;
        return x;
    }

    public int NextRange(int minInclusive, int maxExclusive) {
        if (maxExclusive <= minInclusive) return minInclusive;
        uint span = (uint)(maxExclusive - minInclusive);
        return minInclusive + (int)(NextUInt() % span);
    }
}

/// <summary>
/// 帧同步确定性逻辑接口：格斗 / MOBA / RTS / 小游戏可实现此接口并注入 LockstepSyncModule.SetSimulation。
/// </summary>
public interface ILockstepSimulation {
    void OnInit(int seed, int logicHz, IReadOnlyList<LockstepInitPlayer> initPlayers);
    void OnStep(int frameId, IReadOnlyList<LockstepPlayerInput> inputs, int fixedDtMilli);
    int ComputeStateHash();
    bool TryGetPlayerPosition(int uid, out Vector3 renderPos);
    void GetPlayerUids(List<int> buffer);
}

/// <summary>
/// 内置默认确定性平面移动仿真（使用 FixedInt + SortedDictionary，全端结果 100% 比特一致）。
/// </summary>
public class DefaultLockstepSimulation : ILockstepSimulation {
    private readonly SortedDictionary<int, FixedVec2> _positions = new SortedDictionary<int, FixedVec2>();
    private readonly FixedInt _maxSpeed = FixedInt.FromInt(6); // 6.0 m/s
    private readonly FixedInt _arenaHalfExtent = FixedInt.FromInt(19); // ±19.0 m
    public DeterministicRng Rng { get; private set; }

    public void OnInit(int seed, int logicHz, IReadOnlyList<LockstepInitPlayer> initPlayers) {
        _positions.Clear();
        Rng = new DeterministicRng(seed);
        if (initPlayers == null) {
            return;
        }
        for (int i = 0; i < initPlayers.Count; i++) {
            var p = initPlayers[i];
            _positions[p.uid] = new FixedVec2(FixedInt.FromMilli(p.xMilli), FixedInt.FromMilli(p.zMilli));
        }
    }

    public void OnStep(int frameId, IReadOnlyList<LockstepPlayerInput> inputs, int fixedDtMilli) {
        if (inputs == null || inputs.Count == 0) {
            return;
        }
        FixedInt dt = FixedInt.FromMilli(fixedDtMilli);
        FixedInt stepDist = _maxSpeed * dt;

        for (int i = 0; i < inputs.Count; i++) {
            var input = inputs[i];
            if (!_positions.TryGetValue(input.uid, out FixedVec2 pos)) {
                pos = FixedVec2.Zero;
            }

            FixedVec2 dir = new FixedVec2(
                FixedInt.Clamp(FixedInt.FromMilli(input.ixMilli), -FixedInt.One, FixedInt.One),
                FixedInt.Clamp(FixedInt.FromMilli(input.izMilli), -FixedInt.One, FixedInt.One));

            if (dir.SqrMagnitudeRaw > (long)FixedInt.Scale * FixedInt.Scale) {
                dir = dir.Normalized();
            }

            FixedInt nx = FixedInt.Clamp(pos.X + dir.X * stepDist, -_arenaHalfExtent, _arenaHalfExtent);
            FixedInt nz = FixedInt.Clamp(pos.Z + dir.Z * stepDist, -_arenaHalfExtent, _arenaHalfExtent);
            _positions[input.uid] = new FixedVec2(nx, nz);
        }
    }

    public int ComputeStateHash() {
        unchecked {
            int hash = (int)2166136261u;
            foreach (var kv in _positions) {
                hash = (hash ^ kv.Key) * 16777619;
                hash = (hash ^ kv.Value.X.Raw) * 16777619;
                hash = (hash ^ kv.Value.Z.Raw) * 16777619;
            }
            return hash;
        }
    }

    public bool TryGetPlayerPosition(int uid, out Vector3 renderPos) {
        if (_positions.TryGetValue(uid, out FixedVec2 pos)) {
            renderPos = pos.ToVector3(0.75f);
            return true;
        }
        renderPos = Vector3.zero;
        return false;
    }

    public void GetPlayerUids(List<int> buffer) {
        buffer.Clear();
        foreach (int uid in _positions.Keys) {
            buffer.Add(uid);
        }
    }
}
