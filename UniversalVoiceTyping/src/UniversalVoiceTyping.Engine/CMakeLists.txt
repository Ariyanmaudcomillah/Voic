cmake_minimum_required(VERSION 3.22)
project(UniversalVoiceTypingEngine LANGUAGES C CXX)

set(CMAKE_CXX_STANDARD 17)
set(CMAKE_CXX_STANDARD_REQUIRED ON)
set(CMAKE_C_STANDARD 11)

option(UVT_ENABLE_AVX2 "Build with AVX/AVX2/FMA/F16C SIMD instructions" ON)
option(UVT_FETCH_WHISPER "Fetch whisper.cpp v1.6.2 automatically if missing" ON)
set(WHISPER_CPP_DIR "${CMAKE_CURRENT_SOURCE_DIR}/../../third_party/whisper.cpp" CACHE PATH "Path to whisper.cpp source")

# Enforce Windows 7 SP1 minimum target and static MSVC runtime (/MT) for self-contained deployment
if(WIN32)
    add_compile_definitions(
        _WIN32_WINNT=0x0601
        WINVER=0x0601
        NTDDI_VERSION=0x06010000
        NOMINMAX
        UNICODE
        _UNICODE
        _CRT_SECURE_NO_WARNINGS
        _DISABLE_CONSTEXPR_MUTEX_CONSTRUCTOR
    )
    if(MSVC)
        set(CMAKE_MSVC_RUNTIME_LIBRARY "MultiThreaded$<$<CONFIG:Debug>:Debug>")
        add_compile_options(/utf-8 /EHsc)
    endif()
endif()

# Locate or fetch whisper.cpp (pinned v1.6.2 for Windows 7 SP1 - Windows 11 CPU compatibility)
if(NOT EXISTS "${WHISPER_CPP_DIR}/CMakeLists.txt")
    if(UVT_FETCH_WHISPER)
        include(FetchContent)
        FetchContent_Declare(
            whispercpp
            GIT_REPOSITORY https://github.com/ggml-org/whisper.cpp.git
            GIT_TAG        v1.6.2
            GIT_SHALLOW    TRUE
        )
        set(WHISPER_BUILD_TESTS OFF CACHE BOOL "" FORCE)
        set(WHISPER_BUILD_EXAMPLES OFF CACHE BOOL "" FORCE)
        set(WHISPER_BUILD_SERVER OFF CACHE BOOL "" FORCE)
        set(BUILD_SHARED_LIBS OFF CACHE BOOL "" FORCE)
        if(UVT_ENABLE_AVX2)
            set(WHISPER_NO_AVX OFF CACHE BOOL "" FORCE)
            set(WHISPER_NO_AVX2 OFF CACHE BOOL "" FORCE)
            set(WHISPER_NO_FMA OFF CACHE BOOL "" FORCE)
            set(WHISPER_NO_F16C OFF CACHE BOOL "" FORCE)
            set(GGML_NATIVE OFF CACHE BOOL "" FORCE)
            set(GGML_AVX ON CACHE BOOL "" FORCE)
            set(GGML_AVX2 ON CACHE BOOL "" FORCE)
            set(GGML_FMA ON CACHE BOOL "" FORCE)
            set(GGML_F16C ON CACHE BOOL "" FORCE)
        else()
            set(WHISPER_NO_AVX ON CACHE BOOL "" FORCE)
            set(WHISPER_NO_AVX2 ON CACHE BOOL "" FORCE)
            set(WHISPER_NO_FMA ON CACHE BOOL "" FORCE)
            set(WHISPER_NO_F16C ON CACHE BOOL "" FORCE)
            set(GGML_NATIVE OFF CACHE BOOL "" FORCE)
            set(GGML_AVX OFF CACHE BOOL "" FORCE)
            set(GGML_AVX2 OFF CACHE BOOL "" FORCE)
            set(GGML_FMA OFF CACHE BOOL "" FORCE)
            set(GGML_F16C OFF CACHE BOOL "" FORCE)
        endif()
        FetchContent_MakeAvailable(whispercpp)
        set(WHISPER_CPP_DIR "${whispercpp_SOURCE_DIR}")
    else()
        message(FATAL_ERROR "whisper.cpp not found at ${WHISPER_CPP_DIR}. Run scripts/fetch-whisper-cpp.ps1 first.")
    endif()
else()
    set(WHISPER_BUILD_TESTS OFF CACHE BOOL "" FORCE)
    set(WHISPER_BUILD_EXAMPLES OFF CACHE BOOL "" FORCE)
    set(WHISPER_BUILD_SERVER OFF CACHE BOOL "" FORCE)
    set(BUILD_SHARED_LIBS OFF CACHE BOOL "" FORCE)
    if(UVT_ENABLE_AVX2)
        set(WHISPER_NO_AVX OFF CACHE BOOL "" FORCE)
        set(WHISPER_NO_AVX2 OFF CACHE BOOL "" FORCE)
        set(WHISPER_NO_FMA OFF CACHE BOOL "" FORCE)
        set(WHISPER_NO_F16C OFF CACHE BOOL "" FORCE)
        set(GGML_NATIVE OFF CACHE BOOL "" FORCE)
        set(GGML_AVX ON CACHE BOOL "" FORCE)
        set(GGML_AVX2 ON CACHE BOOL "" FORCE)
        set(GGML_FMA ON CACHE BOOL "" FORCE)
        set(GGML_F16C ON CACHE BOOL "" FORCE)
    else()
        set(WHISPER_NO_AVX ON CACHE BOOL "" FORCE)
        set(WHISPER_NO_AVX2 ON CACHE BOOL "" FORCE)
        set(WHISPER_NO_FMA ON CACHE BOOL "" FORCE)
        set(WHISPER_NO_F16C ON CACHE BOOL "" FORCE)
        set(GGML_NATIVE OFF CACHE BOOL "" FORCE)
        set(GGML_AVX OFF CACHE BOOL "" FORCE)
        set(GGML_AVX2 OFF CACHE BOOL "" FORCE)
        set(GGML_FMA OFF CACHE BOOL "" FORCE)
        set(GGML_F16C OFF CACHE BOOL "" FORCE)
    endif()
    add_subdirectory("${WHISPER_CPP_DIR}" "${CMAKE_CURRENT_BINARY_DIR}/whisper_build" EXCLUDE_FROM_ALL)
endif()

add_library(uvt_engine SHARED
    src/cpu_features.cpp
    src/audio_capture.cpp
    src/whisper_session.cpp
    src/uvt_engine.cpp
)

if(UVT_ENABLE_AVX2)
    set_target_properties(uvt_engine PROPERTIES OUTPUT_NAME "UniversalVoiceTyping.Engine.avx2")
    if(MSVC)
        target_compile_options(uvt_engine PRIVATE /arch:AVX2)
    endif()
else()
    set_target_properties(uvt_engine PROPERTIES OUTPUT_NAME "UniversalVoiceTyping.Engine.sse2")
    if(MSVC AND CMAKE_SIZEOF_VOID_P EQUAL 4)
        target_compile_options(uvt_engine PRIVATE /arch:SSE2)
    endif()
endif()

target_include_directories(uvt_engine PRIVATE
    "${CMAKE_CURRENT_SOURCE_DIR}/include"
    "${CMAKE_CURRENT_SOURCE_DIR}/src"
    "${WHISPER_CPP_DIR}"
    "${WHISPER_CPP_DIR}/include"
    "${WHISPER_CPP_DIR}/ggml/include"
)

target_compile_definitions(uvt_engine PRIVATE UVT_ENGINE_EXPORTS)
target_link_libraries(uvt_engine PRIVATE whisper)

if(WIN32)
    target_link_libraries(uvt_engine PRIVATE ole32 uuid winmm avrt ksuser)
endif()
