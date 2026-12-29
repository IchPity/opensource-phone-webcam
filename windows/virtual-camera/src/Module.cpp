#include "pch.h"
#include "Activator.h"
#include "Trace.h"

namespace
{
    // The class ID of the camera, also known to the Windows app and the installer
    constexpr GUID CameraClass{ 0x124d9465, 0xcbc4, 0x4f96, { 0xb4, 0xb9, 0x20, 0x07, 0x8a, 0xfe, 0x19, 0xf4 } };

    class ClassFactory : public winrt::implements<ClassFactory, IClassFactory>
    {
    public:
        IFACEMETHODIMP CreateInstance(IUnknown* outer, REFIID iid, void** object) noexcept override
        try
        {
            RETURN_HR_IF_NULL(E_POINTER, object);
            *object = nullptr;
            RETURN_HR_IF(CLASS_E_NOAGGREGATION, outer != nullptr);
            return winrt::make_self<Activator>()->QueryInterface(iid, object);
        }
        CATCH_RETURN()

        IFACEMETHODIMP LockServer(BOOL lock) noexcept override
        {
            lock ? ++winrt::get_module_lock() : --winrt::get_module_lock();
            return S_OK;
        }
    };
}

// Does not call DisableThreadLibraryCalls, because the statically linked runtime needs the calls for threads
BOOL APIENTRY DllMain(HMODULE, DWORD reason, void*)
{
    if (reason == DLL_PROCESS_ATTACH)
    {
        StartTracing();
    }
    else if (reason == DLL_PROCESS_DETACH)
    {
        StopTracing();
    }
    return TRUE;
}

_Check_return_ STDAPI DllGetClassObject(_In_ REFCLSID classId, _In_ REFIID iid, _Outptr_ void** object)
try
{
    RETURN_HR_IF_NULL(E_POINTER, object);
    *object = nullptr;
    RETURN_HR_IF(CLASS_E_CLASSNOTAVAILABLE, classId != CameraClass);
    return winrt::make_self<ClassFactory>()->QueryInterface(iid, object);
}
CATCH_RETURN()

__control_entrypoint(DllExport) STDAPI DllCanUnloadNow()
{
    // Every object counts here
    return winrt::get_module_lock() ? S_FALSE : S_OK;
}
