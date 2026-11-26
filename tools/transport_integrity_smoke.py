#!/usr/bin/env python3
"""Deterministic Linux loopback integrity smoke, NOT the ENF TCP/UDP stack.

UDP uses stop-and-wait solely to make intentional omission reproducible. A toy
replay cache repairs an omitted datagram; a separate case expires it. TCP uses
length framing, deliberately fragmented writes and a paused reader. This does
not measure throughput or simulate an ADC, production replay, Windows or a NIC.
"""
import socket
import struct
import threading
import time

N = 64
PAYLOAD = 512


def payload(n):
    return bytes(((n * 29 + i * 13) & 255) for i in range(PAYLOAD))


def recv_exact(sock, count):
    parts = []
    while count:
        data = sock.recv(count)
        if not data:
            raise EOFError('stream ended mid-frame')
        parts.append(data)
        count -= len(data)
    return b''.join(parts)


def udp_case(replay):
    with socket.socket(socket.AF_INET, socket.SOCK_DGRAM) as receiver, \
         socket.socket(socket.AF_INET, socket.SOCK_DGRAM) as sender:
        receiver.bind(('127.0.0.1', 0))
        receiver.settimeout(2)
        addr = receiver.getsockname()
        cache = {}
        received = {}
        for seq in range(N):
            packet = struct.pack('!I', seq) + payload(seq)
            cache[seq] = packet
            if seq != 17:  # injected loss before send, not kernel loss
                sender.sendto(packet, addr)
                data, _ = receiver.recvfrom(1024)
                received[struct.unpack('!I', data[:4])[0]] = data[4:]
        if replay:
            sender.sendto(cache[17], addr)
            data, _ = receiver.recvfrom(1024)
            received[struct.unpack('!I', data[:4])[0]] = data[4:]
        missing = set(range(N)) - set(received)
        ok = all(received[i] == payload(i) for i in received)
        return ok and (not missing if replay else missing == {17})


def tcp_case(truncated):
    with socket.socket() as listener:
        listener.bind(('127.0.0.1', 0)); listener.listen(1)
        with socket.create_connection(listener.getsockname(), timeout=3) as sender:
            receiver, _ = listener.accept()
            with receiver:
                receiver.settimeout(3)
                errors = []
                def write():
                    try:
                        for i in range(N):
                            packet = struct.pack('!II', i, PAYLOAD) + payload(i)
                            if truncated and i == N - 1:
                                packet = packet[:-5]
                            sender.sendall(packet[:3]); sender.sendall(packet[3:])
                        sender.shutdown(socket.SHUT_WR)
                    except Exception as ex:
                        errors.append(ex)
                worker = threading.Thread(target=write)
                worker.start()
                time.sleep(0.05)  # paused consumer, no physical throughput claim
                seen = []
                incomplete = False
                try:
                    for i in range(N):
                        seq, length = struct.unpack('!II', recv_exact(receiver, 8))
                        if length != PAYLOAD or seq != i or recv_exact(receiver, length) != payload(i):
                            raise ValueError('frame corrupted or out of order')
                        seen.append(seq)
                except EOFError:
                    incomplete = True
                worker.join(3)
                return not worker.is_alive() and not errors and (
                    incomplete and len(seen) == N - 1 if truncated else
                    not incomplete and len(seen) == N)


def main():
    cases = [('UDP injected omission is detected', lambda: udp_case(False)),
             ('UDP toy cache replay restores bytes', lambda: udp_case(True)),
             ('TCP framed fragmented stream after reader pause', lambda: tcp_case(False)),
             ('TCP truncated terminal frame is rejected', lambda: tcp_case(True))]
    ok = True
    for name, fn in cases:
        result = fn()
        print(('PASS ' if result else 'FAIL ') + name, flush=True)
        ok &= result
    print('Synthetic loopback only; no ENF TCP, board, Windows or performance result.')
    return 0 if ok else 1


if __name__ == '__main__':
    raise SystemExit(main())
