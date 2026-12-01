#pragma once

// the functions the tests use to control a fake
#if defined(_WIN32)
#   define FAKE_EXPORT extern "C" __declspec(dllexport)
#else
#   define FAKE_EXPORT extern "C" __attribute__((visibility("default")))
#endif
