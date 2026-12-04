# The tests of the protocol core the firmware shares, built for the host under AddressSanitizer (and UndefinedBehaviorSanitizer where there is one).
# cmake -S Tests/Firmware -B <build dir> && cmake --build <build dir> --config Release && ctest --test-dir <build dir> -C Release --output-on-failure
cmake_minimum_required(VERSION 3.15)
project(RGBNetFirmwareTests LANGUAGES C)

set(CMAKE_C_STANDARD 99)
set(CMAKE_C_STANDARD_REQUIRED ON)
set(CMAKE_C_EXTENSIONS OFF)

set(PROTOCOL_DIR "${CMAKE_CURRENT_SOURCE_DIR}/../../RGB.NET.Devices.WS281X/Sketches/RGB.NET_Arduino")

add_executable(rgbnet_protocol_tests test_protocol.c "${PROTOCOL_DIR}/rgbnet_protocol.c")
target_include_directories(rgbnet_protocol_tests PRIVATE "${PROTOCOL_DIR}" "${CMAKE_CURRENT_SOURCE_DIR}")

if(MSVC)
    # The sanitizer does not go with the runtime checks of debug builds
    string(REPLACE "/RTC1" "" CMAKE_C_FLAGS_DEBUG "${CMAKE_C_FLAGS_DEBUG}")
    target_compile_options(rgbnet_protocol_tests PRIVATE /W4 /WX /utf-8 /fsanitize=address /Zi)
    target_link_options(rgbnet_protocol_tests PRIVATE /INCREMENTAL:NO /DEBUG)

    # The runtime of the sanitizer lies next to the compiler, the tests need it next to them
    get_filename_component(MSVC_BIN_DIR "${CMAKE_C_COMPILER}" DIRECTORY)
    file(GLOB ASAN_RUNTIME "${MSVC_BIN_DIR}/clang_rt.asan_dynamic-*.dll")
    add_custom_command(TARGET rgbnet_protocol_tests POST_BUILD COMMAND "${CMAKE_COMMAND}" -E copy_if_different ${ASAN_RUNTIME} "$<TARGET_FILE_DIR:rgbnet_protocol_tests>")
else()
    target_compile_options(rgbnet_protocol_tests PRIVATE -Wall -Wextra -Wpedantic -Werror -g -fno-omit-frame-pointer -fsanitize=address,undefined -fno-sanitize-recover=all)
    target_link_options(rgbnet_protocol_tests PRIVATE -fsanitize=address,undefined)
endif()

enable_testing()
add_test(NAME rgbnet_protocol COMMAND rgbnet_protocol_tests)
