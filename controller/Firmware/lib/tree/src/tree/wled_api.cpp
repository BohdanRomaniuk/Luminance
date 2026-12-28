#include "tree/wled_api.h"

#include <cstring>

namespace tree {
namespace wled {

namespace {

char lower(char c) { return c >= 'A' && c <= 'Z' ? char(c - 'A' + 'a') : c; }

bool isSpace(char c) { return c == ' ' || c == '\t' || c == '\r' || c == '\n'; }

bool startsWith(const char* text, size_t length, const char* word) {
  const size_t wordLength = strlen(word);
  return length >= wordLength && memcmp(text, word, wordLength) == 0;
}

bool sameIgnoringCase(const char* a, const char* b, size_t length) {
  for (size_t i = 0; i < length; ++i) {
    if (lower(a[i]) != lower(b[i])) return false;
  }
  return true;
}

// The value of a top-level key the controller understands, starting at text[0].
void readValue(const char* key, size_t keyLength, const char* text, size_t length, StateRequest& request) {
  if (keyLength == 2 && memcmp(key, "on", 2) == 0) {
    if (startsWith(text, length, "true")) {
      request.hasOn = true;
      request.on = true;
    } else if (startsWith(text, length, "false")) {
      request.hasOn = true;
      request.on = false;
    } else if (startsWith(text, length, "\"t\"")) {
      request.hasOn = true;
      request.toggle = true;
    }
  } else if (keyLength == 3 && memcmp(key, "bri", 3) == 0) {
    int32_t value = 0;
    size_t digits = 0;
    while (digits < length && digits < 6 && text[digits] >= '0' && text[digits] <= '9') {
      value = value * 10 + (text[digits] - '0');
      ++digits;
    }
    if (digits > 0) {
      request.hasBri = true;
      request.bri = value > 255 ? 255 : value;
    }
  }
}

}  // namespace

uint8_t briFromPercent(int32_t percent) {
  if (percent < 0) percent = 0;
  if (percent > 100) percent = 100;
  return uint8_t((percent * 255 + 50) / 100);
}

int32_t percentFromBri(int32_t bri) {
  if (bri < 1) bri = 1;
  if (bri > 255) bri = 255;
  const int32_t percent = (bri * 100 + 127) / 255;
  return percent < 1 ? 1 : percent;
}

bool parseStateRequest(const char* json, size_t length, StateRequest& request) {
  request = StateRequest();
  size_t i = 0;
  while (i < length && isSpace(json[i])) ++i;
  if (i == length || json[i] != '{') return false;

  int depth = 0;
  while (i < length) {
    const char c = json[i];
    if (c == '"') {
      const size_t keyStart = i + 1;
      size_t end = keyStart;
      while (end < length && json[end] != '"') end += json[end] == '\\' ? 2 : 1;
      if (end >= length) return false;  // string not closed
      i = end + 1;
      if (depth == 1) {
        // A string directly inside the outer object followed by a colon is a key.
        size_t j = i;
        while (j < length && isSpace(json[j])) ++j;
        if (j < length && json[j] == ':') {
          ++j;
          while (j < length && isSpace(json[j])) ++j;
          readValue(json + keyStart, end - keyStart, json + j, length - j, request);
          i = j;
        }
      }
      continue;
    }
    if (c == '{' || c == '[') {
      ++depth;
    } else if (c == '}' || c == ']') {
      if (--depth == 0) return true;  // the end of the outer object
      if (depth < 0) return false;
    }
    ++i;
  }
  return false;  // the outer object was not closed
}

namespace ws {

Parse parseHeader(const uint8_t* data, size_t length, FrameHeader& header) {
  if (length < 2) return Parse::NeedMore;
  header = FrameHeader();
  if ((data[0] & 0x70) != 0) return Parse::Invalid;  // extensions, none agreed
  header.fin = (data[0] & 0x80) != 0;
  header.opcode = data[0] & 0x0F;
  header.masked = (data[1] & 0x80) != 0;

  const uint8_t shortLength = data[1] & 0x7F;
  size_t at = 2;
  if (shortLength == 126) {
    if (length < 4) return Parse::NeedMore;
    header.payloadLength = (uint64_t(data[2]) << 8) | data[3];
    at = 4;
  } else if (shortLength == 127) {
    if (length < 10) return Parse::NeedMore;
    if ((data[2] & 0x80) != 0) return Parse::Invalid;
    for (size_t k = 2; k < 10; ++k) header.payloadLength = (header.payloadLength << 8) | data[k];
    at = 10;
  } else {
    header.payloadLength = shortLength;
  }
  if (header.masked) {
    if (length < at + 4) return Parse::NeedMore;
    memcpy(header.mask, data + at, 4);
    at += 4;
  }
  header.headerLength = at;

  switch (header.opcode) {
    case kContinuation:
    case kText:
    case kBinary:
      return Parse::Ok;
    case kClose:
    case kPing:
    case kPong:
      // Control frames are never split and carry at most 125 bytes.
      return header.fin && header.payloadLength <= 125 ? Parse::Ok : Parse::Invalid;
    default:
      return Parse::Invalid;
  }
}

void unmask(uint8_t* data, size_t length, const uint8_t mask[4], size_t offset) {
  for (size_t i = 0; i < length; ++i) data[i] ^= mask[(offset + i) & 3];
}

size_t writeHeader(uint8_t opcode, size_t payloadLength, uint8_t* out) {
  out[0] = uint8_t(0x80 | (opcode & 0x0F));
  if (payloadLength < 126) {
    out[1] = uint8_t(payloadLength);
    return 2;
  }
  if (payloadLength <= 0xFFFF) {
    out[1] = 126;
    out[2] = uint8_t(payloadLength >> 8);
    out[3] = uint8_t(payloadLength);
    return 4;
  }
  out[1] = 127;
  const uint64_t length = payloadLength;
  for (size_t k = 0; k < 8; ++k) out[2 + k] = uint8_t(length >> (56 - 8 * k));
  return 10;
}

}  // namespace ws

bool originAllowed(const char* origin, const char* host) {
  if (origin == nullptr || origin[0] == '\0') return true;  // not a browser
  if (host == nullptr || host[0] == '\0') return false;
  static const char kScheme[] = "http://";
  const size_t schemeLength = sizeof(kScheme) - 1;
  const size_t originLength = strlen(origin);
  const size_t hostLength = strlen(host);
  if (originLength != schemeLength + hostLength) return false;
  return sameIgnoringCase(origin, kScheme, schemeLength) && sameIgnoringCase(origin + schemeLength, host, hostLength);
}

}  // namespace wled
}  // namespace tree
