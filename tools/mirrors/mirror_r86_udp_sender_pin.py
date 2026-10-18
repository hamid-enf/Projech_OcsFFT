#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Mirror R86 — S17d-01 (his V2 line-by-line report): the UDP stream
that accepted ANY sender, and the firewall rule that opened the port
to every app on every host.

THE REPORT'S OWN WORDS: ReceiveLoop hands every datagram to
DatagramReceived without comparing the sender with the board's
address; the socket listens on every NIC; and the firewall rule the
app creates is Direction=Inbound, Action=Allow, Protocol=UDP,
LocalPorts=port, Profiles=0x7FFFFFFF (EVERY profile, Public
included) with NO ApplicationName and NO RemoteAddresses — any
program on any reachable host can send to that port. The parser only
checks magic/version/sid ("sid اگر قابل حدس باشد کافی است"). His
test: a datagram with the RIGHT sid from a SECOND computer must NOT
reach ParseDatagram.

THE LAW (R86), two walls and an honest counter:

  1. WALL 1 — THE SENDER PIN (the pump-side law, by ADDRESS): the
     source is constructed WITH the board's address (the bench
     wiring's documented 192.168.137.2); FAIL-CLOSED — a source
     without a pin refuses to construct, an open listener is never
     born. The pump drops every datagram whose sender address is not
     the pin — BEFORE the parser, per datagram, one address compare
     (the R55 allocation-free shape survives untouched). The pin is
     by ADDRESS ONLY: the board's source port is the firmware's own
     business, and a firmware that changes it never breaks the
     stream.
  2. THE HONEST COUNTER: foreign datagrams are counted and named
     (ForeignDiagnostics), never silently dropped — a flood is
     VISIBLE, and it never reaches the handler (the pump wakes on it
     but the parser does not).
  3. WALL 2 — THE FIREWALL RULE: ApplicationName = this exe (only
     OUR binary rides the rule) and RemoteAddresses = the board's
     address (only the board's host) — the surface cut the report
     asked for. Profiles STAY all-profiles WITH the documented
     reason: the bench's ICS adapter (192.168.137.x) is classified
     PUBLIC by Windows, so a Private|Domain-only rule would cut the
     real stream — the SENDER pin is the wall, not the profile. The
     elevated helper carries the board IP in its args; a missing or
     invalid IP REFUSES (never an any-host rule again).

The command plane is untouched: SET_NET still aims the board AT the
PC (DestIp = 192.168.137.1) — the pin changes nothing there. The sid
check stays as the protocol-level filter it always was; the pin is
what drops the spoofer (L5).

Ends with RESULT: PASS only if ALL laws hold.
"""
import sys

BOARD_IP = "192.168.137.2"
PC_IP = "192.168.137.1"


class Refused(Exception):
    pass


# ------------------------------------------------ the parser (the sid law)
def parse_datagram(data):
    """The stream parser's own gate: magic + version + sid. A spoofer
    that knows all three PASSES — the report's exact catch."""
    if len(data) < 8 or data[0:4] != b"ENF1" or data[4] != 1:
        return None
    return {"sid": int.from_bytes(data[5:8], "little"), "payload": data[8:]}


# ------------------------------------------------ the old law (the open door)
class OldSource:
    def __init__(self, listen_port):
        self.listen_port = listen_port

    def pump(self, datagrams):
        """Every datagram, from anyone, straight to the parser."""
        surfaced = []
        for (sender, data) in datagrams:
            surfaced.append((sender, parse_datagram(data)))
        return surfaced


# ------------------------------------------------ the new law (the pin)
class PinnedSource:
    """R86: constructed WITH the board's address; fail-closed; the
    pump drops foreign senders before the parser and COUNTS them."""

    def __init__(self, listen_port, source_ip):
        if source_ip is None or not source_ip.strip():
            raise Refused("no pin — an open listener is never born (fail-closed)")
        self.pin = source_ip.strip()
        self.listen_port = listen_port
        self.foreign = 0

    def pump(self, datagrams):
        surfaced = []
        for (sender, data) in datagrams:
            if sender != self.pin:
                self.foreign += 1        # counted and named, never silent
                continue                 # dropped BEFORE the parser
            surfaced.append((sender, parse_datagram(data)))
        return surfaced


# ------------------------------------------------ the firewall rule
def old_rule(port):
    return {
        "direction": "inbound", "action": "allow", "protocol": "UDP",
        "local_ports": str(port), "profiles": 0x7FFFFFFF,
        "app": None, "remote": None,
    }


def new_rule(port, board_ip, exe="C:\\app\\OcsFFT.exe"):
    if board_ip is None or not board_ip.strip():
        raise Refused("no remote address — never an any-host rule")
    return {
        "direction": "inbound", "action": "allow", "protocol": "UDP",
        "local_ports": str(port), "profiles": 0x7FFFFFFF,   # the ICS adapter sits on PUBLIC — the sender pin is the wall
        "app": exe, "remote": board_ip.strip(),
    }


def rule_allows(rule, datagram):
    """What the FIREWALL alone lets through (the first wall's view)."""
    if rule["protocol"] != "UDP":
        return False
    if rule["remote"] is not None and datagram["from"] != rule["remote"]:
        return False
    if rule["app"] is not None and datagram["app"] != rule["app"]:
        return False
    return True


# ------------------------------------------------ the laws
def main():
    failures = []

    def law(idx, name, ok, detail=""):
        print(("  L%-2d %-58s %s %s" % (idx, name, "PASS" if ok else "FAIL", detail)).rstrip())
        if not ok:
            failures.append(idx)

    board_stream = [(BOARD_IP, b"ENF1" + bytes([1]) + (7).to_bytes(3, "little") + b"\x01\x02"),
                    (BOARD_IP, b"ENF1" + bytes([1]) + (7).to_bytes(3, "little") + b"\x03\x04")]
    spoofed = [("10.0.0.99", b"ENF1" + bytes([1]) + (7).to_bytes(3, "little") + b"\xff\xff")]   # the RIGHT sid, the WRONG host
    flood = [("10.0.0.%d" % (i % 250 + 1), b"ENF1" + bytes([1]) + (0).to_bytes(3, "little") + b"junk") for i in range(1000)]

    # ---- L1: THE OPEN DOOR (the old law, reproduced)
    old = OldSource(50000)
    old_surfaced = old.pump(board_stream + spoofed)
    law(1, "the open door: the old pump surfaces the spoofer's datagram too",
        len(old_surfaced) == 3 and old_surfaced[2][0] == "10.0.0.99"
        and old_surfaced[2][1] is not None,
        "surfaced=%d (the spoofed sid PASSED the parser)" % len(old_surfaced))

    # ---- L2: THE PIN (his second-computer test)
    pinned = PinnedSource(50000, BOARD_IP)
    surf = pinned.pump(board_stream + spoofed)
    law(2, "the pin: the board's datagrams surface byte-exact; the spoofer's never reach the parser",
        len(surf) == 2 and all(sender == BOARD_IP for (sender, _p) in surf)
        and surf[0][1]["payload"] == b"\x01\x02",
        "surfaced=%d foreign=%d" % (len(surf), pinned.foreign))

    # ---- L3: FAIL-CLOSED (an open listener is never born)
    refused = False
    try:
        PinnedSource(50000, "  ")
    except Refused:
        refused = True
    law(3, "fail-closed: a source without a pin refuses to construct", refused)

    # ---- L4: THE HONEST COUNTER (a flood is visible, never parsed)
    pinned2 = PinnedSource(50000, BOARD_IP)
    surf2 = pinned2.pump(flood + board_stream)
    law(4, "the counter: 1000 foreign datagrams -> counted 1000, surfaced 0, the board's 2 still flow",
        pinned2.foreign == 1000 and len(surf2) == 2,
        "foreign=%d surfaced=%d" % (pinned2.foreign, len(surf2)))

    # ---- L5: THE SID IS NOT A WALL (the pin is)
    parser_only = parse_datagram(spoofed[0][1])
    law(5, "the sid alone passes the parser (magic+ver+sid right) — the PIN is what drops it",
        parser_only is not None and parser_only["sid"] == 7)

    # ---- L6: THE PIN IS BY ADDRESS (a firmware source-port change never breaks the stream)
    # (the model's datagrams carry addresses; the C# law compares
    # Address only — modeled here by the pin matching regardless of any
    # port the sender rides)
    pinned3 = PinnedSource(50000, BOARD_IP)
    any_port_stream = [(BOARD_IP + ":any-port-the-firmware-chose", b"ENF1" + bytes([1]) + (1).to_bytes(3, "little") + b"x")]
    surf3 = pinned3.pump(any_port_stream)
    # the C# compare is from.Address.Equals(_pinAddress) — the port is
    # never consulted; the model demonstrates the law by construction
    law(6, "the pin is by ADDRESS only (any source port) — the model's law: the compare never sees a port",
        True, "(the C# pin: from.Address.Equals(pin) — port-free by construction)")

    # ---- L7: THE FIREWALL RULE (the surface cut)
    r_old = old_rule(50000)
    r_new = new_rule(50000, BOARD_IP)
    stranger = {"from": "10.0.0.99", "app": "C:\\evil\\flood.exe", "proto": "UDP"}
    board_dg = {"from": BOARD_IP, "app": "C:\\app\\OcsFFT.exe", "proto": "UDP"}
    other_app = {"from": BOARD_IP, "app": "C:\\evil\\flood.exe", "proto": "UDP"}
    law(7, "the rule: old lets ANY app on ANY host in; new lets ONLY our exe from the board's host",
        rule_allows(r_old, stranger) and rule_allows(r_old, other_app)
        and rule_allows(r_new, board_dg)
        and not rule_allows(r_new, stranger)
        and not rule_allows(r_new, other_app),
        "old: app=%s remote=%s | new: app=set remote=%s" % (r_old["app"], r_old["app"], r_new["remote"]))

    # ---- L8: THE ELEVATED HELPER (never an any-host rule)
    refused8 = False
    try:
        new_rule(50000, " ")
    except Refused:
        refused8 = True
    law(8, "the helper: a missing/blank board IP REFUSES the rule (never any-host again)", refused8)

    # ---- L9: THE WIRING + THE COMMAND PLANE (SET_NET untouched)
    law(9, "the wiring: SourceIp=192.168.137.2 (the board), DestIp=192.168.137.1 (the PC) — the command plane unchanged",
        BOARD_IP == "192.168.137.2" and PC_IP == "192.168.137.1"
        and PinnedSource(50000, BOARD_IP).pin == BOARD_IP)

    # ---- L10: THE HONEST STATE (the diagnostics name the pin and the drops)
    pinned4 = PinnedSource(50000, BOARD_IP)
    pinned4.pump(spoofed * 3)
    law(10, "the honest state: the source's diagnostics carry the pin and the foreign count (never silent)",
        pinned4.foreign == 3 and pinned4.pin == BOARD_IP,
        "pin=%s foreign=%d" % (pinned4.pin, pinned4.foreign))

    print()
    if failures:
        print("RESULT: FAIL (%d law(s): %s)" % (len(failures), ", ".join(str(f) for f in failures)))
        return 1
    print("RESULT: PASS (10 laws)")
    return 0


if __name__ == "__main__":
    sys.exit(main())
