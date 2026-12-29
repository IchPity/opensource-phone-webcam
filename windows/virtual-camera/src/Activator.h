#pragma once

#include "MediaSource.h"

template <>
inline bool winrt::is_guid_of<IMFActivate>(const winrt::guid& id) noexcept
{
    return winrt::is_guid_of<IMFActivate, IMFAttributes>(id);
}

// Creates the media source on demand. This is what Windows gets for the class ID of the camera.
class Activator : public winrt::implements<Activator, IMFActivate>
{
public:
    Activator();

    // IMFActivate
    IFACEMETHODIMP ActivateObject(REFIID iid, void** object) noexcept override;
    IFACEMETHODIMP ShutdownObject() noexcept override;
    IFACEMETHODIMP DetachObject() noexcept override;

    // IMFAttributes
    IFACEMETHODIMP GetItem(REFGUID key, PROPVARIANT* value) noexcept override;
    IFACEMETHODIMP GetItemType(REFGUID key, MF_ATTRIBUTE_TYPE* type) noexcept override;
    IFACEMETHODIMP CompareItem(REFGUID key, REFPROPVARIANT value, BOOL* result) noexcept override;
    IFACEMETHODIMP Compare(IMFAttributes* other, MF_ATTRIBUTES_MATCH_TYPE type, BOOL* result) noexcept override;
    IFACEMETHODIMP GetUINT32(REFGUID key, UINT32* value) noexcept override;
    IFACEMETHODIMP GetUINT64(REFGUID key, UINT64* value) noexcept override;
    IFACEMETHODIMP GetDouble(REFGUID key, double* value) noexcept override;
    IFACEMETHODIMP GetGUID(REFGUID key, GUID* value) noexcept override;
    IFACEMETHODIMP GetStringLength(REFGUID key, UINT32* length) noexcept override;
    IFACEMETHODIMP GetString(REFGUID key, LPWSTR value, UINT32 size, UINT32* length) noexcept override;
    IFACEMETHODIMP GetAllocatedString(REFGUID key, LPWSTR* value, UINT32* length) noexcept override;
    IFACEMETHODIMP GetBlobSize(REFGUID key, UINT32* size) noexcept override;
    IFACEMETHODIMP GetBlob(REFGUID key, UINT8* value, UINT32 bufferSize, UINT32* size) noexcept override;
    IFACEMETHODIMP GetAllocatedBlob(REFGUID key, UINT8** value, UINT32* size) noexcept override;
    IFACEMETHODIMP GetUnknown(REFGUID key, REFIID iid, void** object) noexcept override;
    IFACEMETHODIMP SetItem(REFGUID key, REFPROPVARIANT value) noexcept override;
    IFACEMETHODIMP DeleteItem(REFGUID key) noexcept override;
    IFACEMETHODIMP DeleteAllItems() noexcept override;
    IFACEMETHODIMP SetUINT32(REFGUID key, UINT32 value) noexcept override;
    IFACEMETHODIMP SetUINT64(REFGUID key, UINT64 value) noexcept override;
    IFACEMETHODIMP SetDouble(REFGUID key, double value) noexcept override;
    IFACEMETHODIMP SetGUID(REFGUID key, REFGUID value) noexcept override;
    IFACEMETHODIMP SetString(REFGUID key, LPCWSTR value) noexcept override;
    IFACEMETHODIMP SetBlob(REFGUID key, const UINT8* value, UINT32 size) noexcept override;
    IFACEMETHODIMP SetUnknown(REFGUID key, IUnknown* object) noexcept override;
    IFACEMETHODIMP LockStore() noexcept override;
    IFACEMETHODIMP UnlockStore() noexcept override;
    IFACEMETHODIMP GetCount(UINT32* count) noexcept override;
    IFACEMETHODIMP GetItemByIndex(UINT32 index, GUID* key, PROPVARIANT* value) noexcept override;
    IFACEMETHODIMP CopyAllItems(IMFAttributes* target) noexcept override;

private:
    wil::com_ptr<IMFAttributes> m_attributes; // Does the work for all methods of IMFAttributes

    std::mutex m_lock;
    winrt::com_ptr<MediaSource> m_source;
};
