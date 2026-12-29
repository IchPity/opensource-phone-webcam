#include "pch.h"
#include "Activator.h"

Activator::Activator()
{
    THROW_IF_FAILED(MFCreateAttributes(&m_attributes, 1));
}

IFACEMETHODIMP Activator::ActivateObject(REFIID iid, void** object) noexcept
try
{
    RETURN_HR_IF_NULL(E_POINTER, object);
    *object = nullptr;
    const std::scoped_lock lock(m_lock);
    if (!m_source || m_source->IsShutdown())
    {
        m_source = MediaSource::Create(m_attributes.get());
    }
    return m_source->QueryInterface(iid, object);
}
CATCH_RETURN()

IFACEMETHODIMP Activator::ShutdownObject() noexcept
{
    const std::scoped_lock lock(m_lock);
    if (m_source)
    {
        m_source->Shutdown();
        m_source = nullptr;
    }
    return S_OK;
}

IFACEMETHODIMP Activator::DetachObject() noexcept
{
    const std::scoped_lock lock(m_lock);
    m_source = nullptr;
    return S_OK;
}

IFACEMETHODIMP Activator::GetItem(REFGUID key, PROPVARIANT* value) noexcept
{
    return m_attributes->GetItem(key, value);
}

IFACEMETHODIMP Activator::GetItemType(REFGUID key, MF_ATTRIBUTE_TYPE* type) noexcept
{
    return m_attributes->GetItemType(key, type);
}

IFACEMETHODIMP Activator::CompareItem(REFGUID key, REFPROPVARIANT value, BOOL* result) noexcept
{
    return m_attributes->CompareItem(key, value, result);
}

IFACEMETHODIMP Activator::Compare(IMFAttributes* other, MF_ATTRIBUTES_MATCH_TYPE type, BOOL* result) noexcept
{
    return m_attributes->Compare(other, type, result);
}

IFACEMETHODIMP Activator::GetUINT32(REFGUID key, UINT32* value) noexcept
{
    return m_attributes->GetUINT32(key, value);
}

IFACEMETHODIMP Activator::GetUINT64(REFGUID key, UINT64* value) noexcept
{
    return m_attributes->GetUINT64(key, value);
}

IFACEMETHODIMP Activator::GetDouble(REFGUID key, double* value) noexcept
{
    return m_attributes->GetDouble(key, value);
}

IFACEMETHODIMP Activator::GetGUID(REFGUID key, GUID* value) noexcept
{
    return m_attributes->GetGUID(key, value);
}

IFACEMETHODIMP Activator::GetStringLength(REFGUID key, UINT32* length) noexcept
{
    return m_attributes->GetStringLength(key, length);
}

IFACEMETHODIMP Activator::GetString(REFGUID key, LPWSTR value, UINT32 size, UINT32* length) noexcept
{
    return m_attributes->GetString(key, value, size, length);
}

IFACEMETHODIMP Activator::GetAllocatedString(REFGUID key, LPWSTR* value, UINT32* length) noexcept
{
    return m_attributes->GetAllocatedString(key, value, length);
}

IFACEMETHODIMP Activator::GetBlobSize(REFGUID key, UINT32* size) noexcept
{
    return m_attributes->GetBlobSize(key, size);
}

IFACEMETHODIMP Activator::GetBlob(REFGUID key, UINT8* value, UINT32 bufferSize, UINT32* size) noexcept
{
    return m_attributes->GetBlob(key, value, bufferSize, size);
}

IFACEMETHODIMP Activator::GetAllocatedBlob(REFGUID key, UINT8** value, UINT32* size) noexcept
{
    return m_attributes->GetAllocatedBlob(key, value, size);
}

IFACEMETHODIMP Activator::GetUnknown(REFGUID key, REFIID iid, void** object) noexcept
{
    return m_attributes->GetUnknown(key, iid, object);
}

IFACEMETHODIMP Activator::SetItem(REFGUID key, REFPROPVARIANT value) noexcept
{
    return m_attributes->SetItem(key, value);
}

IFACEMETHODIMP Activator::DeleteItem(REFGUID key) noexcept
{
    return m_attributes->DeleteItem(key);
}

IFACEMETHODIMP Activator::DeleteAllItems() noexcept
{
    return m_attributes->DeleteAllItems();
}

IFACEMETHODIMP Activator::SetUINT32(REFGUID key, UINT32 value) noexcept
{
    return m_attributes->SetUINT32(key, value);
}

IFACEMETHODIMP Activator::SetUINT64(REFGUID key, UINT64 value) noexcept
{
    return m_attributes->SetUINT64(key, value);
}

IFACEMETHODIMP Activator::SetDouble(REFGUID key, double value) noexcept
{
    return m_attributes->SetDouble(key, value);
}

IFACEMETHODIMP Activator::SetGUID(REFGUID key, REFGUID value) noexcept
{
    return m_attributes->SetGUID(key, value);
}

IFACEMETHODIMP Activator::SetString(REFGUID key, LPCWSTR value) noexcept
{
    return m_attributes->SetString(key, value);
}

IFACEMETHODIMP Activator::SetBlob(REFGUID key, const UINT8* value, UINT32 size) noexcept
{
    return m_attributes->SetBlob(key, value, size);
}

IFACEMETHODIMP Activator::SetUnknown(REFGUID key, IUnknown* object) noexcept
{
    return m_attributes->SetUnknown(key, object);
}

IFACEMETHODIMP Activator::LockStore() noexcept
{
    return m_attributes->LockStore();
}

IFACEMETHODIMP Activator::UnlockStore() noexcept
{
    return m_attributes->UnlockStore();
}

IFACEMETHODIMP Activator::GetCount(UINT32* count) noexcept
{
    return m_attributes->GetCount(count);
}

IFACEMETHODIMP Activator::GetItemByIndex(UINT32 index, GUID* key, PROPVARIANT* value) noexcept
{
    return m_attributes->GetItemByIndex(index, key, value);
}

IFACEMETHODIMP Activator::CopyAllItems(IMFAttributes* target) noexcept
{
    return m_attributes->CopyAllItems(target);
}
