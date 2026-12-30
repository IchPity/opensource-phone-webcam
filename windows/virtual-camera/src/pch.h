#pragma once

#include <windows.h>
#include <unknwn.h> // Before winrt/base.h, so that winrt::implements accepts classic COM interfaces

#include <TraceLoggingProvider.h>
#include <d2d1.h>
#include <dwrite.h>
#include <ks.h>
#include <ksmedia.h>
#include <ksproxy.h>
#include <mfapi.h>
#include <mferror.h>
#include <mfidl.h>
#include <wincodec.h>
#include <wtsapi32.h>

#include <wil/com.h>
#include <wil/resource.h>
#include <wil/result.h>
#include <winrt/base.h>

#include <algorithm>
#include <array>
#include <chrono>
#include <cmath>
#include <deque>
#include <format>
#include <functional>
#include <memory>
#include <mutex>
#include <optional>
#include <span>
#include <string>
#include <string_view>
#include <thread>
#include <utility>
#include <vector>
