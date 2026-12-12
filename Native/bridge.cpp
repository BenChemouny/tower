#include "gekkonet.h"
#include <algorithm>
#include <array>
#include <cstdint>
#include <cstring>
#include <new>
#include <deque>
#include <vector>

#ifdef _WIN32
#define EXPORT extern "C" __declspec(dllexport)
#else
#define EXPORT extern "C" __attribute__((visibility("default")))
#endif

struct Bridge {
    GekkoSession* sdk = nullptr;
    GekkoGameEvent** events = nullptr;
    int local = 0, remote = 1;
    bool online = false, udp = false;
    unsigned local_mask = 0;
    struct Packet { uint64_t peer; std::vector<uint8_t> data; };
    std::array<uint64_t, 4> roster{};
    int players = 2;
    std::deque<Packet> incoming, outgoing;
    std::vector<GekkoNetResult> results;
    std::vector<GekkoNetResult*> result_pointers;
};

struct GameEvent {
    int type, frame;
    uint32_t size;
    int rollback;
    void* data;
    uint32_t* length;
    uint32_t* checksum;
};

struct Status {
    int flags, desync_frame;
    uint32_t last_ping, rollbacks, max_rollback, stalls;
    float average_ping, jitter, frames_ahead;
    int confirmed_frame;
};

// GekkoNet calls the adapter synchronously inside the tick. The pinned SDK
// doesn't pass user data to callbacks, so scope the active bridge to that call.
static thread_local Bridge* active_bridge;
static constexpr int max_packet = 16384;
static constexpr size_t queue_limit = 256;

static void relay_send(GekkoNetAddress* address, const char* data, int length) {
    auto* bridge = active_bridge;
    uint64_t peer = 0;
    if (!bridge || !address || address->size != sizeof(peer) ||
        length <= 0 || length > max_packet || bridge->outgoing.size() >= queue_limit) return;
    std::memcpy(&peer, address->data, sizeof(peer));
    if (!peer || peer == bridge->roster[bridge->local] ||
        std::find(bridge->roster.begin(), bridge->roster.end(), peer) == bridge->roster.end()) return;
    bridge->outgoing.push_back({peer, {data, data + length}});
}

static GekkoNetResult** relay_receive(int* count) {
    auto* bridge = active_bridge;
    *count = 0;
    if (!bridge) return nullptr;
    bridge->results.clear();
    bridge->result_pointers.clear();
    bridge->results.reserve(bridge->incoming.size());
    for (auto& packet : bridge->incoming)
        bridge->results.push_back({{&packet.peer, sizeof(packet.peer)},
                                   static_cast<uint32_t>(packet.data.size()), packet.data.data()});
    for (auto& result : bridge->results)
        bridge->result_pointers.push_back(&result);
    *count = static_cast<int>(bridge->result_pointers.size());
    return bridge->result_pointers.data();
}

// The bridge owns these buffers and clears them after GekkoNet consumes the batch.
static void relay_free(void*) {}
static GekkoNetAdapter relay_adapter{relay_send, relay_receive, relay_free};

EXPORT void tower_close(Bridge* bridge) {
    if (!bridge) return;
    gekko_destroy(&bridge->sdk);
    if (bridge->udp) gekko_default_adapter_destroy();
    delete bridge;
}

static Bridge* open_session(int slot, unsigned short port, const char* endpoint, const uint64_t* roster, int players,
                            uint32_t snapshot_capacity, unsigned char delay,
                            unsigned char prediction, int recording) {
    auto* bridge = new (std::nothrow) Bridge();
    if (!bridge) return nullptr;
    try {
        if (!gekko_create(&bridge->sdk, GekkoGameSession)) throw 0;
        GekkoConfig config{};
        if (players < 2 || players > 4 || slot < 0 || slot >= players) throw 0;
        bridge->players = players;
        config.num_players = players;
        config.input_size = 2;
        config.state_size = snapshot_capacity;
        config.max_input_prediction_window = prediction;
        config.desync_detection = true;
        gekko_start(bridge->sdk, &config);
        GekkoNetAddress peer{};
        if (endpoint) {
            auto* adapter = gekko_default_adapter(port);
            if (!adapter) throw 0;
            bridge->udp = true;
            gekko_net_adapter_set(bridge->sdk, adapter);
            peer = {const_cast<char*>(endpoint), static_cast<uint32_t>(std::strlen(endpoint))};
        } else {
            std::copy_n(roster, players, bridge->roster.begin());
            gekko_net_adapter_set(bridge->sdk, &relay_adapter);
        }
        bridge->online = true;
        bridge->local = slot;
        bridge->remote = slot == 0 ? 1 : 0;
        for (int i = 0; i < players; i++) {
            if (!endpoint) peer = {&bridge->roster[i], sizeof(uint64_t)};
            const bool local = i == slot || (roster && roster[i] == roster[slot]);
            if (gekko_add_actor(bridge->sdk, local ? GekkoLocalPlayer : GekkoRemotePlayer,
                                local ? nullptr : &peer) != i) throw 0;
            if (local) {
                bridge->local_mask |= 1u << i;
                gekko_set_local_delay(bridge->sdk, i, delay);
            }
        }
        gekko_set_disconnect_timeout(bridge->sdk, 8000);
        if (recording && (!gekko_start_recording(bridge->sdk, false, true) ||
                          !gekko_record_checksums(bridge->sdk, 1))) throw 0;
        return bridge;
    } catch (...) {
        tower_close(bridge);
        return nullptr;
    }
}

EXPORT Bridge* tower_open(int slot, unsigned short port, const char* endpoint, uint32_t snapshot_capacity,
                         unsigned char delay, unsigned char prediction, int recording) {
    return open_session(slot, port, endpoint, nullptr, 2, snapshot_capacity, delay, prediction, recording);
}

EXPORT Bridge* tower_open_transport(int slot, uint64_t peer_id, uint32_t snapshot_capacity,
                                   unsigned char delay, unsigned char prediction, int recording) {
    if (slot < 0 || slot > 1) return nullptr;
    uint64_t roster[2]{};
    roster[1 - slot] = peer_id;
    return open_session(slot, 0, nullptr, roster, 2, snapshot_capacity, delay, prediction, recording);
}

EXPORT Bridge* tower_open_roster(int slot, const uint64_t* roster, int players, uint32_t snapshot_capacity,
                                unsigned char delay, unsigned char prediction, int recording) {
    return open_session(slot, 0, nullptr, roster, players, snapshot_capacity, delay, prediction, recording);
}

EXPORT int tower_push_peer_packet(Bridge* bridge, uint64_t peer, const uint8_t* packet, int size) {
    if (!peer || peer == bridge->roster[bridge->local] ||
        std::find(bridge->roster.begin(), bridge->roster.end(), peer) == bridge->roster.end() ||
        size <= 0 || size > max_packet || bridge->incoming.size() >= queue_limit) return 0;
    bridge->incoming.push_back({peer, {packet, packet + size}});
    return 1;
}

EXPORT int tower_push_packet(Bridge* bridge, const uint8_t* packet, int size) {
    return tower_push_peer_packet(bridge, bridge->roster[bridge->remote], packet, size);
}

EXPORT int tower_pop_peer_packet(Bridge* bridge, uint64_t* peer, uint8_t* packet, int capacity) {
    if (bridge->outgoing.empty()) return 0;
    const auto& next = bridge->outgoing.front();
    if (next.data.size() > static_cast<size_t>(capacity)) return -1;
    const int size = static_cast<int>(next.data.size());
    *peer = next.peer;
    std::memcpy(packet, next.data.data(), size);
    bridge->outgoing.pop_front();
    return size;
}

EXPORT int tower_pop_packet(Bridge* bridge, uint8_t* packet, int capacity) {
    uint64_t peer;
    return tower_pop_peer_packet(bridge, &peer, packet, capacity);
}

EXPORT Bridge* tower_replay(const unsigned char* replay, uint32_t length) {
    auto* bridge = new (std::nothrow) Bridge();
    if (!bridge) return nullptr;
    try {
        if (gekko_create(&bridge->sdk, GekkoReplaySession) &&
            gekko_load_replay(bridge->sdk, replay, length)) return bridge;
    } catch (...) {}
    tower_close(bridge);
    return nullptr;
}

// Warm the native connection during the arena entrance without submitting frame zero.
EXPORT int tower_poll(Bridge* bridge) {
    try {
        active_bridge = bridge;
        gekko_network_poll(bridge->sdk);
        active_bridge = nullptr;
        bridge->incoming.clear();
        return 0;
    } catch (...) {
        active_bridge = nullptr;
        return -1;
    }
}

EXPORT int tower_tick_party(Bridge* bridge, uint64_t inputs) {
    for (int i = 0; i < bridge->players; ++i) {
        if ((bridge->local_mask & (1u << i)) == 0) continue;
        const auto input = static_cast<uint16_t>(inputs >> (16 * i));
        uint8_t bytes[] = {static_cast<uint8_t>(input), static_cast<uint8_t>(input >> 8)};
        gekko_add_local_input(bridge->sdk, i, bytes);
    }
    int count = 0;
    try {
        active_bridge = bridge;
        bridge->events = gekko_update_session(bridge->sdk, &count);
        active_bridge = nullptr;
        bridge->incoming.clear();
        return count;
    } catch (...) {
        active_bridge = nullptr;
        return -1;
    }
}

EXPORT int tower_tick(Bridge* bridge, uint16_t input) {
    return tower_tick_party(bridge, static_cast<uint64_t>(input) << (16 * bridge->local));
}

EXPORT void tower_event(Bridge* bridge, int index, GameEvent* output) {
    const auto& event = *bridge->events[index];
    *output = {};
    output->type = event.type;
    switch (event.type) {
    case GekkoAdvanceEvent:
        output->frame = event.data.adv.frame;
        output->size = event.data.adv.input_len;
        output->data = event.data.adv.inputs;
        output->rollback = event.data.adv.rolling_back;
        break;
    case GekkoSaveEvent:
        output->frame = event.data.save.frame;
        output->data = event.data.save.state;
        output->length = event.data.save.state_len;
        output->checksum = event.data.save.checksum;
        break;
    case GekkoLoadEvent:
        output->frame = event.data.load.frame;
        output->size = event.data.load.state_len;
        output->data = event.data.load.state;
        break;
    default: break;
    }
}

EXPORT void tower_status_v2(Bridge* bridge, Status* output) {
    *output = {};
    int count = 0;
    auto events = gekko_session_events(bridge->sdk, &count);
    for (int i = 0; i < count; i++) {
        switch (events[i]->type) {
        case GekkoSessionStarted: output->flags |= 1; break;
        case GekkoPlayerDisconnected: output->flags |= 2; break;
        case GekkoDesyncDetected:
            output->flags |= 4;
            output->desync_frame = events[i]->data.desynced.frame;
            break;
        case GekkoReplayDesync:
            output->flags |= 4;
            output->desync_frame = events[i]->data.replay_desynced.frame;
            break;
        case GekkoReplayFinished: output->flags |= 8; break;
        default: break;
        }
    }
    if (!bridge->online) return;
    GekkoNetworkStats network{};
    GekkoRollbackStats rollback{};
    for (int i = 0; i < bridge->players; i++) {
        if (bridge->local_mask & (1u << i)) continue;
        GekkoNetworkStats peer{};
        gekko_network_stats(bridge->sdk, i, &peer);
        if (peer.avg_ping >= network.avg_ping) network = peer;
    }
    gekko_rollback_stats(bridge->sdk, &rollback);
    output->last_ping = network.last_ping;
    output->average_ping = network.avg_ping;
    output->jitter = network.jitter;
    output->rollbacks = rollback.total_count;
    output->max_rollback = rollback.max_frames;
    output->stalls = rollback.total_stalls;
    output->frames_ahead = gekko_frames_ahead(bridge->sdk);
    output->confirmed_frame = rollback.confirmed_frame;
}

EXPORT const unsigned char* tower_recording(Bridge* bridge, uint32_t* length) {
    return gekko_stop_recording(bridge->sdk, length);
}
