#include "storage.h"

#include <LittleFS.h>
#include <Preferences.h>
#include <esp_random.h>

#include <cstring>
#include <new>

#include "config.h"
#include "tree/led_map.h"

namespace storage {

namespace {

constexpr char kNamespace[] = "luminance";
constexpr char kName[] = "name";
constexpr char kTimeZone[] = "timeZone";
constexpr char kText[] = "text";
constexpr char kHomeName[] = "homeName";
constexpr char kHomePassword[] = "homePass";
constexpr char kOwnPassword[] = "ownPass";

constexpr char kLayout[] = "/layout";
constexpr char kLayoutNew[] = "/layout.new";
constexpr char kFilm[] = "/film";  // and the number of its place
constexpr char kFilmNew[] = "/film.new";
constexpr char kPartition[] = "spiffs";  // the usual name of the data area, see partitions.csv

Preferences prefs;
bool filesReady = false;

// What the places for pictures hold, read once: searching the data area takes time.
FilmEntry filmEntries[tree::kFilmSlots];
bool filmsKnown = false;

void putString(const char* key, const String& value) {
  if (value.isEmpty()) {
    if (prefs.isKey(key)) prefs.remove(key);
  } else if (prefs.getString(key, "") != value) {
    prefs.putString(key, value);
  }
}

// The parameters of an effect are stored together, under "fx" and the key of the effect.
String paramsKey(tree::EffectId id) { return String("fx") + tree::effectInfo(id).key; }

void loadParams(tree::EffectId id, tree::ParamValues& params) {
  const tree::EffectInfo& info = tree::effectInfo(id);
  const String key = paramsKey(id);
  int32_t stored[tree::kMaxParams];
  if (!prefs.isKey(key.c_str())) return;
  // A later version may have added parameters at the end; those keep their defaults.
  const size_t bytes = prefs.getBytes(key.c_str(), stored, sizeof stored);
  for (uint8_t p = 0; p < info.paramCount && (p + 1) * sizeof(int32_t) <= bytes; ++p) {
    params.value[p] = tree::limitParam(info.params[p], stored[p]);
  }
}

void saveParams(tree::EffectId id, const tree::ParamValues& params) {
  const size_t bytes = tree::effectInfo(id).paramCount * sizeof(int32_t);
  const tree::ParamValues initial = tree::initialParams(id);
  const String key = paramsKey(id);
  if (std::memcmp(params.value, initial.value, bytes) == 0) {
    if (prefs.isKey(key.c_str())) prefs.remove(key.c_str());
    return;
  }
  int32_t stored[tree::kMaxParams];
  const bool same = prefs.isKey(key.c_str()) && prefs.getBytes(key.c_str(), stored, sizeof stored) == bytes &&
                    std::memcmp(params.value, stored, bytes) == 0;
  if (!same) prefs.putBytes(key.c_str(), params.value, bytes);
}

// Asks first whether the file is there: the library reports every failure to open one.
File openFile(const char* path) { return filesReady && LittleFS.exists(path) ? LittleFS.open(path, "r") : File(); }

FileData readFile(File& from, size_t longest) {
  FileData file;
  const size_t size = from ? from.size() : 0;
  if (size == 0 || size > longest) return file;
  file.data.reset(new (std::nothrow) uint8_t[size]);
  if (file.data == nullptr || from.read(file.data.get(), size) != size) return FileData();
  file.length = size;
  return file;
}

FileData readLayout(const char* path) {
  File from = openFile(path);
  FileData file = readFile(from, tree::kMaxMapFile);
  return tree::checkMap(file.data.get(), file.length) == tree::MapError::None ? std::move(file) : FileData();
}

void removeFile(const char* path) {
  if (filesReady && LittleFS.exists(path)) LittleFS.remove(path);
}

String filmPath(uint8_t slot) { return String(kFilm) + slot; }

FilmEntry readFilmEntry(File& file) {
  FilmEntry entry;
  if (file.read(reinterpret_cast<uint8_t*>(&entry.header), sizeof entry.header) == sizeof entry.header) entry.bytes = file.size();
  return entry;
}

void readFilmEntries() {
  filmsKnown = true;
  if (!filesReady) return;
  File root = LittleFS.open("/");
  while (File file = root.openNextFile()) {
    const String name = String("/") + file.name();
    int32_t slot = 0;
    if (!name.startsWith(kFilm) || !tree::parseInt(name.c_str() + sizeof kFilm - 1, slot)) continue;
    if (slot >= 0 && slot < tree::kFilmSlots) filmEntries[slot] = readFilmEntry(file);
  }
}

}  // namespace

void begin() {
  prefs.begin(kNamespace, false);
  filesReady = LittleFS.begin(true, "/littlefs", 5, kPartition);  // true: set it up the first time
  if (!filesReady) Serial.println("The data area cannot be used; a map will not survive a restart");
}

void load(Choices& choices) {
  for (uint8_t i = 0; i < tree::kSettingCount; ++i) {
    const tree::Setting setting = tree::Setting(i);
    const tree::SettingInfo& info = tree::settingInfo(setting);
    choices.settings.set(setting, prefs.getInt(info.key, info.initial));
  }
  for (uint8_t i = 0; i < tree::kEffectCount; ++i) loadParams(tree::EffectId(i), choices.params[i]);
  if (prefs.isKey(kText)) choices.setText(prefs.getString(kText, "").c_str());
}

void save(const Choices& choices) {
  for (uint8_t i = 0; i < tree::kSettingCount; ++i) {
    const tree::Setting setting = tree::Setting(i);
    const tree::SettingInfo& info = tree::settingInfo(setting);
    const int32_t value = choices.settings.get(setting);
    // A value that was never stored reads back as the default, so defaults are not written at
    // all and a changed default in a later firmware takes effect.
    if (prefs.getInt(info.key, info.initial) != value) prefs.putInt(info.key, value);
  }
  for (uint8_t i = 0; i < tree::kEffectCount; ++i) saveParams(tree::EffectId(i), choices.params[i]);
  putString(kText, choices.text);
}

String name() { return prefs.isKey(kName) ? prefs.getString(kName, config::kName) : String(config::kName); }
void setName(const String& name) { putString(kName, name); }

String timeZone() {
  return prefs.isKey(kTimeZone) ? prefs.getString(kTimeZone, config::kTimeZone) : String(config::kTimeZone);
}
void setTimeZone(const String& rule) { putString(kTimeZone, rule); }

String homeName() { return prefs.isKey(kHomeName) ? prefs.getString(kHomeName, "") : String(); }
String homePassword() { return prefs.isKey(kHomePassword) ? prefs.getString(kHomePassword, "") : String(); }

void setHome(const String& name, const String& password) {
  putString(kHomeName, name);
  putString(kHomePassword, password);
}

void forgetHome() { setHome("", ""); }

String ownPassword() {
  if (prefs.isKey(kOwnPassword)) return prefs.getString(kOwnPassword, "");
  // Without letters and digits that are easily confused when somebody types them in.
  constexpr char kLetters[] = "abcdefghjkmnpqrstuvwxyz23456789";
  constexpr uint32_t kCount = sizeof kLetters - 1;
  String password;
  while (password.length() < 10) {
    const uint32_t random = esp_random() >> 27;  // 0 to 31
    if (random < kCount) password += kLetters[random];
  }
  prefs.putString(kOwnPassword, password);
  return password;
}

FileData layout() { return readLayout(kLayout); }

bool setLayout(const uint8_t* file, size_t length) {
  if (!filesReady) return false;
  File f = LittleFS.open(kLayoutNew, "w");
  if (!f) return false;
  const bool written = f.write(file, length) == length;
  f.close();
  // Read back before it takes the place of the old one, so a full or worn memory cannot cost
  // the map that was there.
  if (!written || readLayout(kLayoutNew).length != length) {
    LittleFS.remove(kLayoutNew);
    return false;
  }
  return LittleFS.rename(kLayoutNew, kLayout);
}

void forgetLayout() { removeFile(kLayout); }

const FilmEntry& filmEntry(uint8_t slot) {
  if (!filmsKnown) readFilmEntries();
  return filmEntries[slot];
}

File openFilm(uint8_t slot) { return filmEntry(slot).bytes > 0 ? LittleFS.open(filmPath(slot), "r") : File(); }

FileData film(uint8_t slot) {
  File from = openFilm(slot);
  FileData file = readFile(from, tree::kMaxFilmFile);
  return tree::checkFilm(file.data.get(), file.length) == tree::FilmError::None ? std::move(file) : FileData();
}

void forgetFilm(uint8_t slot) {
  if (filmEntry(slot).bytes == 0) return;
  LittleFS.remove(filmPath(slot));
  filmEntries[slot] = FilmEntry();
}

bool FilmWriter::begin() {
  if (file_) cancel();  // one that broke off
  check_ = tree::FilmCheck();
  length_ = 0;
  if (filesReady) file_ = LittleFS.open(kFilmNew, "w");
  return bool(file_);
}

bool FilmWriter::add(const uint8_t* piece, size_t length) {
  check_.add(piece, length);
  length_ += length;
  return file_.write(piece, length) == length;
}

bool FilmWriter::finish(uint8_t slot) {
  file_.close();
  filmEntry(slot);  // so that the list is there before it is changed
  File written = LittleFS.open(kFilmNew, "r");
  const FilmEntry entry = readFilmEntry(written);
  written.seek(0);
  tree::FilmCheck check;
  uint8_t piece[256];
  size_t read = 0;
  while (const size_t now = written.read(piece, sizeof piece)) {
    check.add(piece, now);
    read += now;
  }
  written.close();
  if (read != length_ || check.result() != tree::FilmError::None || !LittleFS.rename(kFilmNew, filmPath(slot))) {
    removeFile(kFilmNew);
    return false;
  }
  filmEntries[slot] = entry;
  return true;
}

void FilmWriter::cancel() {
  file_.close();
  removeFile(kFilmNew);
}

void eraseAll() {
  const String password = ownPassword();
  prefs.clear();
  prefs.putString(kOwnPassword, password);
  forgetLayout();
  for (uint8_t slot = 0; slot < tree::kFilmSlots; ++slot) forgetFilm(slot);
}

}  // namespace storage
