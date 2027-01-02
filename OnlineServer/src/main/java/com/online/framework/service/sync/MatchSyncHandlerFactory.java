package com.online.framework.service.sync;

import java.util.EnumMap;
import java.util.Map;
import java.util.function.Supplier;

/**
 * 同步策略工厂：按 MatchSyncMode 创建独立于传输层的 MatchSyncHandler。
 * 新业务可在启动阶段通过 register 注册自定义实现。
 */
public class MatchSyncHandlerFactory {

    private final Map<MatchSyncMode, Supplier<MatchSyncHandler>> registry = new EnumMap<>(MatchSyncMode.class);

    public MatchSyncHandlerFactory() {
        register(MatchSyncMode.RELAY_STATE_OP, RelayStateOpSyncHandler::new);
        register(MatchSyncMode.STATE_SNAPSHOT, StateSnapshotSyncHandler::new);
        register(MatchSyncMode.TURN_BASED, TurnBasedSyncHandler::new);
        register(MatchSyncMode.AOI_NEAREST, AoiNearestSyncHandler::new);
        register(MatchSyncMode.AUTHORITATIVE_TICK, AuthoritativeTickSyncHandler::new);
        register(MatchSyncMode.LOCKSTEP, LockstepSyncHandler::new);
    }

    public void register(MatchSyncMode mode, Supplier<MatchSyncHandler> supplier) {
        if (mode != null && supplier != null) {
            registry.put(mode, supplier);
        }
    }

    public MatchSyncHandler create(MatchSyncMode mode) {
        MatchSyncMode target = mode != null ? mode : MatchSyncMode.RELAY_STATE_OP;
        Supplier<MatchSyncHandler> supplier = registry.get(target);
        if (supplier != null) {
            return supplier.get();
        }
        return new RelayStateOpSyncHandler();
    }
}
