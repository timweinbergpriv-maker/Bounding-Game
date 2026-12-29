#!/usr/bin/env bash
# Puts two games behind two home routers on one Linux machine and checks whether they get
# through to each other. Needs root, iproute2 and iptables; nothing leaves the machine.
#
#   dotnet build tools/natlab -c Release -o /tmp/natlab
#   tools/natlab/lab.sh              all cases
#   tools/natlab/lab.sh cone ipv6    only these
#   tools/natlab/lab.sh world cone cone
#                                    only builds the two homes and keeps them until Ctrl+C, to start
#                                    the real game in them:
#                                    ip netns exec lab-a godot ... -- --host --stun=203.0.113.1:3478,203.0.113.2:3478
#                                    ip netns exec lab-b godot ... -- --stun=203.0.113.1:3478,203.0.113.2:3478
#
# Each router lets everything out and nothing in that was not asked for, like the ones at home.
# "cone" keeps one outside port per game, "symmetric" takes a new one for every destination.
set -u

BIN=${NATLAB_BIN:-/tmp/natlab}
WORK=$(mktemp -d)
SPACES="lab-inet lab-ra lab-rb lab-a lab-a2 lab-b"

in_ns() { local space=$1; shift; ip netns exec "lab-$space" "$@"; }

clean() {
  [ -n "${SERVER:-}" ] && kill "$SERVER" 2>/dev/null && wait "$SERVER" 2>/dev/null
  SERVER=""
  for space in $SPACES; do ip netns del "$space" 2>/dev/null; done
}

# router <name> <outside v4> <home net number> <cone|symmetric|open> <ipv6: yes|no>
router() {
  local name=$1 outside=$2 net=$3 kind=$4 v6=$5
  ip netns add "lab-r$name"
  ip link add "wan-$name" type veth peer name "up-$name"
  ip link set "wan-$name" netns "lab-r$name"
  ip link set "up-$name" netns lab-inet
  in_ns inet ip link set "up-$name" master br0 up
  in_ns "r$name" ip link set lo up
  in_ns "r$name" ip addr add "$outside/24" dev "wan-$name"
  in_ns "r$name" ip link set "wan-$name" up
  in_ns "r$name" ip link add "br-$name" type bridge
  in_ns "r$name" ip addr add "192.168.$net.1/24" dev "br-$name"
  in_ns "r$name" ip link set "br-$name" up
  in_ns "r$name" sysctl -qw net.ipv4.ip_forward=1
  local random=""
  [ "$kind" = symmetric ] && random="--random-fully"
  in_ns "r$name" iptables -t nat -A POSTROUTING -o "wan-$name" -j MASQUERADE $random
  [ "$kind" = open ] && in_ns "r$name" iptables -t nat -A PREROUTING -i "wan-$name" -p udp --dport 24680 -j DNAT --to "192.168.$net.2:24680"
  in_ns "r$name" iptables -A INPUT -i "wan-$name" -p udp -j DROP
  in_ns "r$name" iptables -P FORWARD DROP
  in_ns "r$name" iptables -A FORWARD -i "br-$name" -j ACCEPT
  in_ns "r$name" iptables -A FORWARD -m conntrack --ctstate ESTABLISHED,RELATED,DNAT -j ACCEPT
  if [ "$v6" = yes ]; then
    in_ns "r$name" sysctl -qw net.ipv6.conf.all.forwarding=1
    in_ns "r$name" ip -6 addr add "2001:db8:ffff::$net/64" dev "wan-$name" nodad
    in_ns "r$name" ip -6 addr add "2001:db8:$net::1/64" dev "br-$name" nodad
    in_ns "r$name" ip -6 route add default via 2001:db8:ffff::ff
    in_ns inet ip -6 route add "2001:db8:$net::/64" via "2001:db8:ffff::$net"
    in_ns "r$name" ip6tables -P FORWARD DROP
    in_ns "r$name" ip6tables -A FORWARD -i "br-$name" -j ACCEPT
    in_ns "r$name" ip6tables -A FORWARD -m conntrack --ctstate ESTABLISHED,RELATED -j ACCEPT
  fi
}

# computer <name> <router name> <home net number> <last number of its address> <ipv6: yes|no>
computer() {
  local name=$1 at=$2 net=$3 last=$4 v6=$5
  ip netns add "lab-$name"
  ip link add "eth-$name" type veth peer name "port-$name"
  ip link set "eth-$name" netns "lab-$name"
  ip link set "port-$name" netns "lab-r$at"
  in_ns "r$at" ip link set "port-$name" master "br-$at" up
  in_ns "$name" ip link set lo up
  in_ns "$name" ip addr add "192.168.$net.$last/24" dev "eth-$name"
  in_ns "$name" ip link set "eth-$name" up
  in_ns "$name" ip route add default via "192.168.$net.1"
  if [ "$v6" = yes ]; then
    in_ns "$name" ip -6 addr add "2001:db8:$net::$last/64" dev "eth-$name" nodad
    in_ns "$name" ip -6 route add default via "2001:db8:$net::1"
  fi
}

# world <kind of router a> <kind of router b> <ipv6: yes|no>
world() {
  clean
  ip netns add lab-inet
  in_ns inet ip link set lo up
  in_ns inet ip link add br0 type bridge
  in_ns inet ip addr add 203.0.113.1/24 dev br0
  in_ns inet ip addr add 203.0.113.2/24 dev br0
  if [ "$3" = yes ]; then
    in_ns inet ip -6 addr add 2001:db8:ffff::ff/64 dev br0 nodad
    in_ns inet sysctl -qw net.ipv6.conf.all.forwarding=1
  fi
  in_ns inet ip link set br0 up
  router a 203.0.113.10 1 "$1" "$3"
  router b 203.0.113.20 2 "$2" "$3"
  computer a a 1 2 "$3"
  computer a2 a 1 3 "$3"
  computer b b 2 2 "$3"
  ip netns exec lab-inet dotnet "$BIN/natlab.dll" stun 203.0.113.1 203.0.113.2 &
  SERVER=$!
  sleep 1
}

# play <where the joining game runs> <answers: yes|no> [outage: no|line|routers]: 0 if both heard each other.
# With an outage the line between the homes is dead for 12 seconds once the two have met, and they have to
# find each other again by themselves. "routers" also makes both routers forget who was talking to whom,
# as after a restart.
play() {
  local folder outage=${3:-no}
  folder=$(mktemp -d -p "$WORK")
  export NATLAB_OUTAGE=$([ "$outage" = no ] && echo 0 || echo 1)
  ip netns exec lab-a dotnet "$BIN/natlab.dll" host "$folder" 203.0.113.1 203.0.113.2 &
  local host=$!
  NATLAB_NO_ANSWER=$([ "$2" = no ] && echo 1 || echo 0) ip netns exec "lab-$1" dotnet "$BIN/natlab.dll" join "$folder" 203.0.113.1 203.0.113.2 &
  local join=$!
  if [ "$outage" != no ]; then
    for _ in $(seq 150); do [ -e "$folder/met" ] && break; sleep 0.2; done
    sleep 1
    echo "-- the line is dead"
    in_ns inet ip link set br0 down
    sleep 12
    if [ "$outage" = routers ]; then
      in_ns ra conntrack -F 2>/dev/null
      in_ns rb conntrack -F 2>/dev/null
      echo "-- both routers have forgotten everything"
    fi
    in_ns inet ip link set br0 up
    echo "-- the line is back"
  fi
  wait "$join"
  local joined=$?
  wait "$host"
  [ $? -eq 0 ] && [ "$joined" -eq 0 ]
}

failures=0
# check <name> <expected: through|blocked> <router a> <router b> <ipv6> <joining computer> <answers> [outage]
check() {
  local name=$1 expected=$2
  if [ ${#WANTED[@]} -gt 0 ] && [[ ! " ${WANTED[*]} " == *" $name "* ]]; then return; fi
  if [ "$5" = yes ] && [ ! -e /proc/sys/net/ipv6 ]; then echo "== $name: left out, this machine has no IPv6"; return; fi
  echo "== $name: router a $3, router b $4, IPv6 $5, joining from $6, answer $7"
  world "$3" "$4" "$5"
  local result=blocked
  play "$6" "$7" "${8:-no}" && result=through
  if [ "$result" = "$expected" ]; then echo "== $name: $result, as expected"; else echo "== $name: $result, EXPECTED $expected"; failures=$((failures + 1)); fi
}

trap 'clean; rm -rf "$WORK"' EXIT

if [ "${1:-}" = world ]; then
  world "${2:-cone}" "${3:-cone}" no
  echo "Two homes stand: lab-a and lab-a2 behind one router, lab-b behind another. Address servers: 203.0.113.1 and 203.0.113.2, port 3478."
  wait "$SERVER"
  exit 0
fi

WANTED=("$@")

check cone            through cone      cone      no  b  yes
check no-answer       blocked cone      cone      no  b  no
check same-home       through cone      cone      no  a2 no
check open-port       through open      cone      no  b  no
check symmetric-host  blocked symmetric cone      no  b  yes
check symmetric-join  blocked cone      symmetric no  b  yes
check ipv6            through symmetric symmetric yes b  yes
check ipv6-no-answer  blocked symmetric symmetric yes b  no
check outage          through cone      cone      no  b  yes line
check outage-routers  through cone      cone      no  b  yes routers

echo "$failures unexpected"
exit "$failures"
