#include "tree/request_guard.h"

#include <cstddef>
#include <cstring>

namespace tree {

namespace {

char lower(char c) { return c >= 'A' && c <= 'Z' ? char(c - 'A' + 'a') : c; }

// Exactly four numbers from 0 to 255, separated by dots, and nothing else.
bool isAddressInNumbers(const char* text, size_t length) {
  int parts = 0;
  size_t i = 0;
  while (i < length) {
    int value = 0;
    size_t digits = 0;
    while (i < length && text[i] >= '0' && text[i] <= '9' && digits < 3) {
      value = value * 10 + (text[i] - '0');
      ++i;
      ++digits;
    }
    if (digits == 0 || value > 255) return false;
    ++parts;
    if (i == length) break;
    if (text[i] != '.' || parts == 4) return false;
    ++i;
    if (i == length) return false;  // ends in a dot
  }
  return parts == 4;
}

bool sameIgnoringCase(const char* text, size_t length, const char* word, const char* ending) {
  const size_t wordLength = strlen(word), endingLength = strlen(ending);
  if (length != wordLength + endingLength) return false;
  for (size_t i = 0; i < wordLength; ++i) {
    if (lower(text[i]) != lower(word[i])) return false;
  }
  for (size_t i = 0; i < endingLength; ++i) {
    if (lower(text[wordLength + i]) != lower(ending[i])) return false;
  }
  return true;
}

}  // namespace

bool hostIsOwn(const char* host, const char* ownName) {
  if (host == nullptr || host[0] == '\0') return true;
  const char* colon = strchr(host, ':');
  const size_t length = colon != nullptr ? size_t(colon - host) : strlen(host);
  return isAddressInNumbers(host, length) || sameIgnoringCase(host, length, ownName, "") ||
         sameIgnoringCase(host, length, ownName, ".local");
}

}  // namespace tree
