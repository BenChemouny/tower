# FetchContent can repeat its patch step when reconfiguring an existing checkout.
set(patch "${CMAKE_CURRENT_LIST_DIR}/confirmed-frame.patch")
execute_process(COMMAND git apply --reverse --check "${patch}" RESULT_VARIABLE applied ERROR_QUIET)
if(NOT applied EQUAL 0)
    execute_process(COMMAND git apply "${patch}" COMMAND_ERROR_IS_FATAL ANY)
endif()
