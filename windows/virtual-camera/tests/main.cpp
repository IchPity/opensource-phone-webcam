// Tests the camera DLL without registering it, see README.md

#include "pch.h"
#include "Camera.h"
#include "Test.h"

namespace
{
    constexpr double LongestTest = 60'000;

    constexpr char Usage[] =
        R"(Usage:
  PhoneWebcam.VirtualCamera.Tests.exe [group ...]
      Runs the tests of these groups, or all that do not need the registered
      camera. Several groups can run at the same time in different windows.
  PhoneWebcam.VirtualCamera.Tests.exe --list
      Lists all tests.
)";

    // Ends the program if a test hangs
    class Watchdog
    {
    public:
        explicit Watchdog(const Test& test) : m_thread([&test](std::stop_token stop) { Watch(test, stop); })
        {
        }

    private:
        static void Watch(const Test& test, std::stop_token stop)
        {
            std::mutex lock;
            std::condition_variable_any stopped;
            std::unique_lock guard(lock);
            stopped.wait_for(guard, stop, std::chrono::duration<double, std::milli>(LongestTest), [] { return false; });
            if (!stop.stop_requested())
            {
                std::cout << std::format("FAILED  {}/{}: hangs", test.group, test.name) << std::endl;
                TerminateProcess(GetCurrentProcess(), 1);
            }
        }

        std::jthread m_thread;
    };

    std::string Describe(const std::exception& error)
    {
        const auto failure = dynamic_cast<const wil::ResultException*>(&error);
        if (!failure)
        {
            return error.what();
        }
        const wil::FailureInfo& info = failure->GetFailureInfo();
        return std::format("{}({}): error {:08X} {}", info.pszFile ? info.pszFile : "", info.uLineNumber,
            static_cast<unsigned>(info.hr), info.pszCode ? info.pszCode : "");
    }

    bool Run(const Test& test)
    {
        const Watchdog watchdog(test);
        const double start = Now();
        std::string problem;
        try
        {
            test.run();
            // Media Foundation may still hold objects of the camera for a moment
            WAIT_FOR(Library().CanUnloadNow() == S_OK, 2000);
        }
        catch (const std::exception& error)
        {
            problem = Describe(error);
        }
        std::cout << std::format("{}  {}/{} ({:.1f} s){}{}", problem.empty() ? "ok    " : "FAILED", test.group, test.name,
                         (Now() - start) / 1000, problem.empty() ? "" : "\n        ", problem)
                  << std::endl;
        return problem.empty();
    }
}

std::vector<Test>& AllTests()
{
    static std::vector<Test> tests;
    return tests;
}

void Fail(const std::string& message, const char* file, int line)
{
    throw std::runtime_error(std::format("{}({}): {}", std::string_view(file).substr(std::string_view(file).rfind('\\') + 1), line, message));
}

void Note(const std::string& text)
{
    std::cout << "        " << text << std::endl;
}

double Now()
{
    static const auto start = std::chrono::steady_clock::now();
    return std::chrono::duration<double, std::milli>(std::chrono::steady_clock::now() - start).count();
}

void WaitFor(const std::function<bool()>& condition, double limit, const char* file, int line)
{
    const double end = Now() + limit;
    while (!condition())
    {
        if (Now() > end)
        {
            Fail(std::format("waited in vain for {:.0f} ms", limit), file, line);
        }
        std::this_thread::sleep_for(std::chrono::milliseconds(1));
    }
}

int main(int count, char* values[])
try
{
    const std::vector<std::string_view> arguments(values + 1, values + count);
    std::vector<Test> tests = AllTests();
    if (arguments.size() == 1 && arguments[0] == "--list")
    {
        for (const Test& test : tests)
        {
            std::cout << test.group << '/' << test.name << '\n';
        }
        return 0;
    }

    for (const std::string_view group : arguments)
    {
        if (std::ranges::find(tests, group, &Test::group) == tests.end())
        {
            std::cout << "There is no group " << group << ".\n\n" << Usage;
            return 2;
        }
    }
    std::erase_if(tests, [&](const Test& test) {
        return !arguments.empty() && std::ranges::find(arguments, test.group) == arguments.end();
    });

    // Keeps the measured times right while other programs use the processor
    SetPriorityClass(GetCurrentProcess(), ABOVE_NORMAL_PRIORITY_CLASS);
    const auto com = wil::CoInitializeEx(COINIT_MULTITHREADED);
    THROW_IF_FAILED(MFStartup(MF_VERSION));
    const auto shutdown = wil::scope_exit([] { MFShutdown(); });

    const auto failures = std::ranges::count_if(tests, [](const Test& test) { return !Run(test); });
    std::cout << std::format("\n{} of {} tests passed in {:.0f} s.", tests.size() - failures, tests.size(), Now() / 1000)
              << std::endl;
    return failures == 0 ? 0 : 1;
}
catch (const std::exception& error)
{
    std::cout << "FAILED: " << Describe(error) << std::endl;
    return 1;
}
