#pragma once

#include <Arduino.h>

// Builds JSON text. Takes care of commas and of escaping.
class Json {
 public:
  explicit Json(size_t expectedLength) { text_.reserve(expectedLength); }

  Json& object(const char* key = nullptr) { return open(key, '{'); }
  Json& array(const char* key = nullptr) { return open(key, '['); }
  Json& endObject() { return close('}'); }
  Json& endArray() { return close(']'); }

  Json& add(const char* key, bool value) { return raw(key, value ? "true" : "false"); }
  Json& add(const char* key, int32_t value) { return raw(key, String(value).c_str()); }
  Json& add(const char* key, uint32_t value) { return raw(key, String(value).c_str()); }
  // Written out by hand: the printf of this chip cannot print 64-bit numbers, and "%lld"
  // comes out as the letters "ld", which is not JSON.
  Json& add(const char* key, int64_t value) {
    char buffer[24];
    char* digits = buffer + sizeof(buffer);
    *--digits = '\0';
    uint64_t rest = value < 0 ? 0 - uint64_t(value) : uint64_t(value);
    do {
      *--digits = char('0' + rest % 10);
      rest /= 10;
    } while (rest != 0);
    if (value < 0) *--digits = '-';
    return raw(key, digits);
  }
  Json& add(const char* key, const char* value) {
    start(key);
    quoted(value);
    return *this;
  }
  Json& add(const char* key, const String& value) { return add(key, value.c_str()); }

  const String& text() const { return text_; }

  // What has been written so far, for sending a long answer in parts; the rest goes on from there.
  String take() {
    String part = std::move(text_);
    text_ = String();
    return part;
  }

 private:
  void start(const char* key) {
    if (needComma_) text_ += ',';
    needComma_ = true;
    if (key != nullptr) {
      quoted(key);
      text_ += ':';
    }
  }
  Json& raw(const char* key, const char* value) {
    start(key);
    text_ += value;
    return *this;
  }
  Json& open(const char* key, char bracket) {
    start(key);
    text_ += bracket;
    needComma_ = false;
    return *this;
  }
  Json& close(char bracket) {
    text_ += bracket;
    needComma_ = true;
    return *this;
  }
  void quoted(const char* value) {
    text_ += '"';
    for (const char* p = value; *p != '\0'; ++p) {
      const unsigned char c = static_cast<unsigned char>(*p);
      if (c == '"' || c == '\\') {
        text_ += '\\';
        text_ += char(c);
      } else if (c < 0x20) {
        char escaped[8];
        snprintf(escaped, sizeof(escaped), "\\u%04x", c);
        text_ += escaped;
      } else {
        text_ += char(c);
      }
    }
    text_ += '"';
  }

  String text_;
  bool needComma_ = false;
};

