#pragma once

// A minimal test framework. Each TEST registers itself under the name of its group and fails by throwing.

struct Test
{
    std::string_view group;
    std::string_view name;
    void (*run)();
};

std::vector<Test>& AllTests();

#define TEST(group, name)                                                                                              \
    static void group##name();                                                                                         \
    static const bool group##name##IsRegistered = (AllTests().push_back({ #group, #name, group##name }), true);        \
    static void group##name()

[[noreturn]] void Fail(const std::string& message, const char* file, int line);

#define CHECK(condition)                                                                                               \
    do                                                                                                                 \
    {                                                                                                                  \
        if (!(condition))                                                                                              \
        {                                                                                                              \
            Fail(#condition, __FILE__, __LINE__);                                                                      \
        }                                                                                                              \
    } while (false)

template <typename Expected, typename Actual>
void CheckEqual(const Expected& expected, const Actual& actual, const char* text, const char* file, int line)
{
    if (!(expected == static_cast<Expected>(actual)))
    {
        Fail(std::format("{} is {} instead of {}", text, actual, expected), file, line);
    }
}

#define CHECK_EQUAL(expected, actual) CheckEqual(expected, actual, #actual, __FILE__, __LINE__)

inline void CheckBetween(double lowest, double value, double highest, const char* text, const char* file, int line)
{
    if (!(value >= lowest && value <= highest))
    {
        Fail(std::format("{} is {:.2f}, not between {:.2f} and {:.2f}", text, value, lowest, highest), file, line);
    }
}

#define CHECK_BETWEEN(lowest, value, highest) CheckBetween(lowest, value, highest, #value, __FILE__, __LINE__)

inline void CheckResult(HRESULT expected, HRESULT actual, const char* text, const char* file, int line)
{
    if (expected != actual)
    {
        Fail(std::format("{} returns {:08X} instead of {:08X}", text, static_cast<unsigned>(actual),
                 static_cast<unsigned>(expected)),
            file, line);
    }
}

#define CHECK_RESULT(expected, call) CheckResult(expected, call, #call, __FILE__, __LINE__)

// Prints a measured value below the name of the test
void Note(const std::string& text);

// Milliseconds since some fixed moment
double Now();
void SleepUntil(double time);

// Waits until the condition is true. Fails if that takes longer than the limit.
void WaitFor(const std::function<bool()>& condition, double limit, const char* file, int line);

#define WAIT_FOR(condition, limit) WaitFor([&] { return condition; }, limit, __FILE__, __LINE__)
