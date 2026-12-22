import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import vm from "node:vm";

const observers = new Map();
const prefs = new Map();
let filter;
const guard = readFileSync(new URL("../src/VpnGuard.cfg", import.meta.url), "utf8");
const blocked = {type: "http", host: "127.0.0.1", port: 9};
const context = {
  Ci: {nsIContentPolicy: {TYPE_DOCUMENT: 6}},
  Cr: {NS_ERROR_BLOCKED_BY_POLICY: -1},
  Cc: {"@mozilla.org/network/protocol-proxy-service;1": {
    getService: () => ({
      newProxyInfo: () => blocked,
      registerChannelFilter: f => {filter = f;}
    })
  }},
  Services: {obs: {addObserver: (f, name) => observers.set(name, f)}},
  lockPref: (name, value) => prefs.set(name, value),
};
vm.runInNewContext(guard, context);
assert.equal(context.holyGuardReady, true);
assert.equal(observers.size, 2);
assert.equal(prefs.get("network.proxy.failover_direct"), false);

// "actual" is the route observers see, which can differ from the filtered one.
function check(expected, url, proxyInfo = null, extra = {}, actual) {
  const u = new URL(url);
  const properties = new Map();
  const channel = {
    URI: {schemeIs: scheme => u.protocol === scheme + ":", asciiHost: u.hostname, port: Number(u.port || -1)},
    QueryInterface() {return this;},
    loadInfo: {externalContentPolicyType: 6},
    proxyInfo,
    setPropertyAsAUTF8String: (name, value) => properties.set(name, value),
    getPropertyAsAUTF8String(name) {
      if (!properties.has(name)) throw Error("Missing property");
      return properties.get(name);
    },
    cancel() {this.cancelled = true;},
    ...extra
  };
  let result;
  filter.applyFilter(channel, proxyInfo, {onProxyFilterResult(value) {result = value;}});
  if (actual === undefined) assert.equal(result !== blocked, expected, url);
  else channel.proxyInfo = actual;
  for (const observer of observers.values()) {
    channel.cancelled = false;
    observer(channel);
    assert.equal(!channel.cancelled, expected, url);
  }
}

const search = "https://search.invalid/?q=fixture";
const proton = {sourceId: "vpn@proton.ch", type: "https", host: "proxy.invalid", port: 4443, failoverProxy: {type: "direct"}};
check(false, search);
check(false, search, {type: "direct"});
check(false, search, {...proton, sourceId: "other"});
check(false, search, {...proton, type: "http"});
check(true, search, proton);
assert.equal(proton.failoverProxy, blocked);
assert.equal(blocked.failoverProxy, undefined);
check(false, search, blocked);
check(false, search, Object.freeze({...proton, failoverProxy: {type: "direct"}}));
check(false, search);
check(false, "wss://socket.invalid/");
// Firefox upgrades WebSockets from an HTTPS request whose route is an untagged copy.
const copy = {...proton, sourceId: "", failoverProxy: {...blocked}};
const socket = "https://socket.invalid/";
check(true, socket, proton, {}, copy);
check(true, socket, proton, {}, {...copy, failoverProxy: null});
check(false, socket, proton, {}, {...copy, host: "other.invalid"});
check(false, socket, proton, {}, {...copy, port: 443});
check(false, socket, proton, {}, {...copy, type: "http"});
check(false, socket, proton, {}, {...copy, sourceId: "other"});
const fallback = {...copy, failoverProxy: {type: "direct"}};
check(true, socket, proton, {}, fallback);
assert.equal(fallback.failoverProxy, blocked);
check(false, socket, proton, {}, Object.freeze({...copy, failoverProxy: {type: "direct"}}));
check(false, socket, proton, {}, {type: "direct"});
check(false, socket, proton, {}, null);
check(false, socket, null, {}, copy);
check(false, socket, {...proton, sourceId: "other"}, {}, copy);
check(false, socket, copy);
check(true, "https://account.proton.me/");
check(false, "http://account.proton.me/");
check(false, "https://account.proton.me:8443/");
check(false, "https://account.proton.me.other.invalid/");
check(false, "https://addons.mozilla.org/");
check(true, "https://addons.mozilla.org/", null, {loadInfo: {triggeringPrincipal: {isSystemPrincipal: true}}});
check(true, "https://resolver.invalid/", null, {isTRRServiceChannel: true});
check(false, "https://resolver.invalid/");
console.log("PASS  Guard route, disconnect, fallback, API and maintenance checks");
