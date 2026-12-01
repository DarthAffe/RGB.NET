#pragma once

// the functions the tests use to control a fake, and the ones of SDKs without a header declaring them
#if defined(_WIN32)
#   define FAKE_EXPORT extern "C" __declspec(dllexport)
#else
#   define FAKE_EXPORT extern "C" __attribute__((visibility("default")))
#endif
