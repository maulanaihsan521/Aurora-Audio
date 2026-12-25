add_library(AuroraAudioEngine STATIC
    loopback_engine.cpp
    loopback_engine.h
)
target_include_directories(AuroraAudioEngine PUBLIC ${CMAKE_CURRENT_SOURCE_DIR})
target_include_directories(AuroraAudioEngine PRIVATE ${CMAKE_CURRENT_SOURCE_DIR}/../common)
target_link_libraries(AuroraAudioEngine PUBLIC AuroraDsp AuroraAnalyzer ole32 uuid propsys)
