cmake_minimum_required(VERSION 3.20)
project(AuroraAudioNative VERSION 1.0.0 LANGUAGES CXX)

if(NOT WIN32)
    message(FATAL_ERROR "AuroraAudio native modules require Windows (Core Audio / WASAPI).")
endif()

set(CMAKE_CXX_STANDARD 20)
set(CMAKE_CXX_STANDARD_REQUIRED ON)
set(CMAKE_CXX_EXTENSIONS OFF)

add_compile_definitions(UNICODE _UNICODE NOMINMAX WIN32_LEAN_AND_MEAN)
add_compile_options(/W3 /permissive- /Zc:__cplusplus /utf-8 /EHsc)

option(AURORA_BUILD_TESTS "Build native test executables" ON)

add_subdirectory(AuroraAudio.Analyzer)
add_subdirectory(AuroraAudio.DSP)
add_subdirectory(AuroraAudio.AudioEngine)
add_subdirectory(AuroraAudio.DeviceDetection)
add_subdirectory(AuroraAudio.NativeBridge)
add_subdirectory(AuroraAudio.APO)
if(AURORA_BUILD_TESTS)
    enable_testing()
    add_subdirectory(tests)
endif()
