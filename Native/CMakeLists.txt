cmake_minimum_required(VERSION 3.20)
project(TowerGekko LANGUAGES CXX)
include(FetchContent)
FetchContent_Declare(gekkonet
    GIT_REPOSITORY https://github.com/HeatXD/GekkoNet.git
    GIT_TAG 236f9fdc15d043502e1eef24eb975a17dffe98a8
    PATCH_COMMAND ${CMAKE_COMMAND} -P ${CMAKE_CURRENT_SOURCE_DIR}/apply-confirmed-frame.cmake)
FetchContent_MakeAvailable(gekkonet)
add_library(tower_gekko SHARED bridge.cpp)
if(WIN32)
    set_target_properties(tower_gekko PROPERTIES PREFIX "")
endif()
target_compile_features(tower_gekko PRIVATE cxx_std_20)
target_link_libraries(tower_gekko PRIVATE GekkoNet)
install(TARGETS tower_gekko LIBRARY DESTINATION . RUNTIME DESTINATION .)
install(FILES "${gekkonet_SOURCE_DIR}/LICENSE" DESTINATION . RENAME GekkoNet-LICENSE.txt)
