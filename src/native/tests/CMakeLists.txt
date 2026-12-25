add_executable(dsp_tests dsp_tests.cpp)
target_link_libraries(dsp_tests PRIVATE AuroraDsp AuroraAnalyzer)
target_include_directories(dsp_tests PRIVATE ${CMAKE_CURRENT_SOURCE_DIR}/../common)

add_executable(apo_tests apo_tests.cpp)
target_include_directories(apo_tests PRIVATE ${CMAKE_CURRENT_SOURCE_DIR}/../common ${CMAKE_CURRENT_SOURCE_DIR}/../AuroraAudio.APO)
target_link_libraries(apo_tests PRIVATE ole32 uuid)
add_dependencies(apo_tests AuroraAudioAPO)

add_executable(device_tests device_tests.cpp)
target_include_directories(device_tests PRIVATE ${CMAKE_CURRENT_SOURCE_DIR}/../common)
target_link_libraries(device_tests PRIVATE ole32 winmm)
add_dependencies(device_tests AuroraAudioNative)

add_test(NAME dsp_tests COMMAND dsp_tests)
add_test(NAME apo_tests COMMAND apo_tests $<TARGET_FILE:AuroraAudioAPO>)
add_test(NAME device_tests COMMAND device_tests $<TARGET_FILE:AuroraAudioNative>)
