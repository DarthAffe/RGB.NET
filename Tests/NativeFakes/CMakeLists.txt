# The fakes of the native vendor SDKs, built against their official headers. RGB.NET.Devices.Tests builds them into its output.
cmake_minimum_required(VERSION 3.15)
project(RGBNetNativeFakes LANGUAGES C CXX)

set(CMAKE_CXX_STANDARD 17)
set(CMAKE_CXX_STANDARD_REQUIRED ON)
set(CMAKE_CXX_VISIBILITY_PRESET hidden)
set(CMAKE_C_STANDARD 99)
set(CMAKE_C_VISIBILITY_PRESET hidden)

# No runtime has to be installed next to the fakes
set(CMAKE_MSVC_RUNTIME_LIBRARY "MultiThreaded$<$<CONFIG:Debug>:Debug>")

if(NOT FAKES_OUTPUT_DIR)
    set(FAKES_OUTPUT_DIR "${CMAKE_BINARY_DIR}/out")
endif()

# A fake gets the file name of the SDK it replaces
function(add_fake name)
    add_library(${name} SHARED ${ARGN})
    set_target_properties(${name} PROPERTIES
                          PREFIX ""
                          RUNTIME_OUTPUT_DIRECTORY "$<1:${FAKES_OUTPUT_DIR}>"
                          LIBRARY_OUTPUT_DIRECTORY "$<1:${FAKES_OUTPUT_DIR}>")
    if(MSVC)
        target_compile_options(${name} PRIVATE /W4 /WX /utf-8)
    else()
        target_compile_options(${name} PRIVATE -Wall -Wextra -Werror)
    endif()

    # Unique symbols would keep the fake loaded, the tests of SDKs without a disconnect check that it is unloaded
    if(CMAKE_CXX_COMPILER_ID STREQUAL "GNU")
        target_compile_options(${name} PRIVATE $<$<COMPILE_LANGUAGE:CXX>:-fno-gnu-unique>)
    endif()
endfunction()

# The protocol core of the firmware, the WS281X tests talk to it like to an Arduino
set(PROTOCOL_DIR "${CMAKE_CURRENT_SOURCE_DIR}/../../RGB.NET.Devices.WS281X/Sketches/RGB.NET_Arduino")
add_fake(rgbnet_firmware Firmware/FakeFirmware.cpp "${PROTOCOL_DIR}/rgbnet_protocol.c")
target_include_directories(rgbnet_firmware PRIVATE "${PROTOCOL_DIR}")

add_fake(iCUESDK Corsair/FakeICUESDK.cpp)
target_include_directories(iCUESDK PRIVATE Corsair/include)

add_fake(CUESDK CorsairLegacy/FakeCUESDK.cpp)
target_include_directories(CUESDK PRIVATE CorsairLegacy/include)

add_fake(wooting-rgb-sdk Wooting/FakeWootingRgbSdk.cpp)
target_include_directories(wooting-rgb-sdk PRIVATE Wooting/include)
# The header only marks the exports on Windows
set_target_properties(wooting-rgb-sdk PROPERTIES CXX_VISIBILITY_PRESET default)

add_fake(LogitechLedEnginesWrapper Logitech/FakeLogitechLedSdk.cpp)
target_include_directories(LogitechLedEnginesWrapper PRIVATE Logitech/include)
# The header does not mark the exports, on Windows they are listed like in the SDK
set_target_properties(LogitechLedEnginesWrapper PROPERTIES CXX_VISIBILITY_PRESET default)
if(WIN32)
    target_sources(LogitechLedEnginesWrapper PRIVATE Logitech/LogitechLedEnginesWrapper.def)
endif()

# The types of the Chroma SDK, the strings of Mystic Light, the COM of Aura and the header of Cooler Master need the ones of Windows
if(WIN32)
    add_fake(RzChromaSDK Razer/FakeRzChromaSDK.cpp)
    target_include_directories(RzChromaSDK PRIVATE Razer/include)

    add_fake(MysticLight_SDK Msi/FakeMysticLightSdk.cpp)
    target_link_libraries(MysticLight_SDK PRIVATE oleaut32)

    add_fake(AuraSdk Asus/FakeAuraSdk.cpp)
    target_link_libraries(AuraSdk PRIVATE ole32 oleaut32)

    # The header links the import library of the SDK, the fake is the library
    add_fake(CMSDK CoolerMaster/FakeCMSDK.cpp CoolerMaster/CMSDK.def)
    target_include_directories(CMSDK PRIVATE CoolerMaster/include)
    target_link_options(CMSDK PRIVATE "/NODEFAULTLIB:.\\SDKDLL.lib" "/NODEFAULTLIB:.\\SDKDLL64.lib")
endif()
