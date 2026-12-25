#pragma once

#include <Arduino.h>

#include "tree/wifi_rules.h"

// Wi-Fi, the clock, and the task that runs everything network related. Apart from start(),
// all functions are for that task only: the web page and the app are served from it as well.
namespace network {

// Start the network task. Call once, after storage::begin() and shared.begin().
void start();

struct WifiState {
  tree::JoinState link = tree::JoinState::Idle;     // the connection to the home network
  tree::JoinState attempt = tree::JoinState::Idle;  // what became of the details typed in last
  tree::WifiOrders::Own own = tree::WifiOrders::Own::Off;
  String homeName;     // empty: none stored
  String ownName;
  String ownPassword;  // of the own network
};
WifiState wifi();

const String& id();    // unlike that of any other controller
const String& host();  // its name in the home network, without ".local"
const String& name();  // the name the user has chosen
void setName(const String& name);

// Try a home network. It is stored only if it works; the answer is in wifi().attempt.
void joinHome(const String& name, const String& password);
void forgetHome();

// Back to the state of a new controller, with a restart.
void forgetEverything();

void setTimeZone(const String& rule);
// The time from a phone, for houses without internet. Ignored once the internet has answered.
void setTime(int64_t utc);

// One of the user's own pictures has been stored or deleted; it may be the one that is shown.
void filmChanged();

// Restart in about a second, leaving time to answer the request.
void restartSoon();

}  // namespace network

// The web page and its API (web.cpp). Both run inside the network task.
namespace web {

void begin();
void poll();

}  // namespace web
