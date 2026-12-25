add_library(AuroraDsp STATIC
    biquad.cpp
    biquad.h
    dsp_processor.cpp
    dsp_processor.h
)
target_include_directories(AuroraDsp PUBLIC ${CMAKE_CURRENT_SOURCE_DIR})
target_include_directories(AuroraDsp PRIVATE ${CMAKE_CURRENT_SOURCE_DIR}/../common)
