#pragma once

namespace tree {

// Was a web request meant for the controller, or for some other site?
//
// A site on the internet can point its own name at an address inside the home ("DNS
// rebinding"). A browser then takes the controller's answers for part of that site and
// lets the site's page read them and send any request it likes. Such requests still name
// the foreign site as the host they are meant for, and that gives them away.
//
// `host` is the request's Host header. It is the controller's own if it is an address in
// numbers (192.168.1.50), `ownName`, or `ownName`.local; a port after a colon is ignored
// and so is upper or lower case. An empty host is accepted too: browsers always send one,
// so a request without it is no browser being tricked.
bool hostIsOwn(const char* host, const char* ownName);

}  // namespace tree
