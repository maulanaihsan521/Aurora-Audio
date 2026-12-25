add_library(AuroraAudioNative SHARED
    aurora_api.cpp
)
target_compile_definitions(AuroraAudioNative PRIVATE AURORA_NATIVE_EXPORTS)
target_include_directories(AuroraAudioNative PRIVATE ${CMAKE_CURRENT_SOURCE_DIR}/../common)
target_link_libraries(AuroraAudioNative PRIVATE AuroraDsp AuroraAnalyzer AuroraAudioEngine AuroraDeviceDetection)
set_target_properties(AuroraAudioNative PROPERTIES OUTPUT_NAME "AuroraAudioNative" PREFIX "")
