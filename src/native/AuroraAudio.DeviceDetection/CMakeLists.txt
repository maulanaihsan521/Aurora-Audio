add_library(AuroraDeviceDetection STATIC
    device_manager.cpp
    device_manager.h
)
target_include_directories(AuroraDeviceDetection PUBLIC ${CMAKE_CURRENT_SOURCE_DIR})
target_include_directories(AuroraDeviceDetection PRIVATE ${CMAKE_CURRENT_SOURCE_DIR}/../common)
target_link_libraries(AuroraDeviceDetection PUBLIC ole32 uuid propsys)
