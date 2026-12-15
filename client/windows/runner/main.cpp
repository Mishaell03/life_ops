#include <flutter/dart_project.h>
#include <flutter/flutter_view_controller.h>
#include <windows.h>
#include <string>

#include "app_links/app_links_plugin_c_api.h"

#include "flutter_window.h"
#include "utils.h"

static bool SendLoginLinkToInstance() {
  HWND window = FindWindowW(L"FLUTTER_RUNNER_WIN32_WINDOW", L"LifeOps");
  if (window == nullptr) return false;
  SendAppLink(window);
  if (IsIconic(window)) ShowWindow(window, SW_RESTORE);
  SetForegroundWindow(window);
  return true;
}

// Current-user registration, including unpackaged development builds.
static void RegisterLoginProtocol() {
  wchar_t executable[32768];
  const DWORD length = GetModuleFileNameW(nullptr, executable, 32768);
  if (length == 0 || length >= 32768) return;
  HKEY protocol;
  if (RegCreateKeyExW(HKEY_CURRENT_USER, L"Software\\Classes\\lifeops", 0,
                      nullptr, 0, KEY_WRITE, nullptr, &protocol, nullptr) !=
      ERROR_SUCCESS) return;
  const wchar_t empty[] = L"";
  RegSetValueExW(protocol, L"URL Protocol", 0, REG_SZ,
                 reinterpret_cast<const BYTE*>(empty), sizeof(empty));
  HKEY command;
  if (RegCreateKeyExW(protocol, L"shell\\open\\command", 0, nullptr, 0,
                      KEY_WRITE, nullptr, &command, nullptr) == ERROR_SUCCESS) {
    const std::wstring value = L"\"" + std::wstring(executable, length) + L"\" \"%1\"";
    RegSetValueExW(command, nullptr, 0, REG_SZ,
                   reinterpret_cast<const BYTE*>(value.c_str()),
                   static_cast<DWORD>((value.size() + 1) * sizeof(wchar_t)));
    RegCloseKey(command);
  }
  RegCloseKey(protocol);
}

int APIENTRY wWinMain(_In_ HINSTANCE instance, _In_opt_ HINSTANCE prev,
                      _In_ wchar_t *command_line, _In_ int show_command) {
  if (SendLoginLinkToInstance()) return EXIT_SUCCESS;
  RegisterLoginProtocol();
  // Attach to console when present (e.g., 'flutter run') or create a
  // new console when running with a debugger.
  if (!::AttachConsole(ATTACH_PARENT_PROCESS) && ::IsDebuggerPresent()) {
    CreateAndAttachConsole();
  }

  // Initialize COM, so that it is available for use in the library and/or
  // plugins.
  ::CoInitializeEx(nullptr, COINIT_APARTMENTTHREADED);

  flutter::DartProject project(L"data");

  std::vector<std::string> command_line_arguments =
      GetCommandLineArguments();

  project.set_dart_entrypoint_arguments(std::move(command_line_arguments));

  FlutterWindow window(project);
  Win32Window::Point origin(10, 10);
  Win32Window::Size size(1280, 720);
  if (!window.Create(L"LifeOps", origin, size)) {
    return EXIT_FAILURE;
  }
  window.SetQuitOnClose(true);

  ::MSG msg;
  while (::GetMessage(&msg, nullptr, 0, 0)) {
    ::TranslateMessage(&msg);
    ::DispatchMessage(&msg);
  }

  ::CoUninitialize();
  return EXIT_SUCCESS;
}
