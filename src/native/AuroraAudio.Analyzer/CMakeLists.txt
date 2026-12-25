add_library(AuroraAnalyzer STATIC
    fft.cpp
    fft.h
    spectrum_analyzer.cpp
    spectrum_analyzer.h
)
target_include_directories(AuroraAnalyzer PUBLIC ${CMAKE_CURRENT_SOURCE_DIR})
target_include_directories(AuroraAnalyzer PRIVATE ${CMAKE_CURRENT_SOURCE_DIR}/../common)
