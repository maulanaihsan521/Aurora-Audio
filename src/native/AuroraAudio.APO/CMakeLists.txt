add_library(AuroraAudioAPO SHARED
    AuroraApo.cpp
    AuroraApo.h
    AuroraApoDll.cpp
    AuroraApo.def
)
target_include_directories(AuroraAudioAPO PRIVATE ${CMAKE_CURRENT_SOURCE_DIR}/../common)
target_link_libraries(AuroraAudioAPO PRIVATE AuroraDsp ole32 uuid)
set_target_properties(AuroraAudioAPO PROPERTIES OUTPUT_NAME "AuroraAudioAPO" PREFIX "")
