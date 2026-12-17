import { useEffect, useState } from 'react';
import type { ChangeEvent, FormEvent } from 'react';
import { Plus, Search, Filter } from 'lucide-react';
import { getErrorMessage, driverApi, vehicleApi } from '../services/api';
import type { Driver, Vehicle } from '../types';

type DriverForm = Omit<Driver, 'driverId' | 'assignedVehicle'>;

const emptyForm: DriverForm = { name: '', phone: '', assignedVehicleId: null, isActive: true };

export default function Drivers() {
  const [drivers, setDrivers] = useState<Driver[]>([]);
  const [vehicles, setVehicles] = useState<Vehicle[]>([]);
  const [loading, setLoading] = useState(true);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [searchTerm, setSearchTerm] = useState('');
  const [showActiveOnly, setShowActiveOnly] = useState(false);
  const [showModal, setShowModal] = useState(false);
  const [modalMode, setModalMode] = useState<'create' | 'edit'>('create');
  const [form, setForm] = useState<DriverForm>(emptyForm);
  const [editId, setEditId] = useState<number | null>(null);
  const [formError, setFormError] = useState<string | null>(null);
  const [submitting, setSubmitting] = useState(false);
  const [selectedDrivers, setSelectedDrivers] = useState<number[]>([]);

  useEffect(() => {
    Promise.all([driverApi.getAll(), vehicleApi.getAll()])
      .then(([driverRes, vehicleRes]) => {
        setDrivers(driverRes.data);
        setVehicles(vehicleRes.data);
        setLoadError(null);
      })
      .catch((error: unknown) => setLoadError(getErrorMessage(error, 'Failed to load drivers')))
      .finally(() => setLoading(false));
  }, []);

  const filteredDrivers = drivers.filter((d) =>
    (d.name.toLowerCase().includes(searchTerm.toLowerCase()) ||
      d.phone.toLowerCase().includes(searchTerm.toLowerCase())) &&
    (!showActiveOnly || d.isActive));

  const isAllSelected = filteredDrivers.length > 0 &&
    filteredDrivers.every((d) => selectedDrivers.includes(d.driverId));

  const openCreate = () => {
    setForm(emptyForm);
    setModalMode('create');
    setEditId(null);
    setFormError(null);
    setShowModal(true);
  };

  const openEdit = (driver: Driver) => {
    setForm({ name: driver.name, phone: driver.phone,
      assignedVehicleId: driver.assignedVehicleId, isActive: driver.isActive });
    setModalMode('edit');
    setEditId(driver.driverId);
    setFormError(null);
    setShowModal(true);
  };

  const handleChange = (event: ChangeEvent<HTMLInputElement | HTMLSelectElement>) => {
    const target = event.target;
    const { name, value } = target;
    const nextValue = target instanceof HTMLInputElement && target.type === 'checkbox'
      ? target.checked
      : name === 'assignedVehicleId'
        ? (value ? Number(value) : null)
        : value;
    setForm((previous) => ({ ...previous, [name]: nextValue }));
  };

  const handleSubmit = async (event: FormEvent) => {
    event.preventDefault();
    setSubmitting(true);
    setFormError(null);
    try {
      if (modalMode === 'create') {
        const res = await driverApi.create(form);
        setDrivers((previous) => [...previous, res.data]);
      } else if (editId !== null) {
        const res = await driverApi.update(editId, { ...form, driverId: editId });
        setDrivers((previous) => previous.map((d) => d.driverId === editId ? res.data : d));
      }
      setShowModal(false);
    } catch (error: unknown) {
      setFormError(getErrorMessage(error, 'Error saving driver'));
    } finally {
      setSubmitting(false);
    }
  };

  const handleDelete = async (id: number) => {
    if (!window.confirm('Delete this driver?')) return;
    try {
      await driverApi.delete(id);
      setDrivers((previous) => previous.filter((d) => d.driverId !== id));
    } catch (error: unknown) {
      window.alert(getErrorMessage(error, 'Failed to delete driver'));
    }
  };

  if (loading) return <div className="p-8 text-center">Loading drivers…</div>;
  if (loadError) return <div className="p-8 text-center text-red-600">{loadError}</div>;

  return (
    <div className="p-4">
      <div className="flex justify-between items-center mb-4">
        <h1 className="text-2xl font-bold">Driver Management</h1>
        <button onClick={openCreate} className="btn-primary flex items-center gap-2">
          <Plus className="w-4 h-4" /> Add Driver
        </button>
      </div>

      <div className="flex gap-2 mb-4">
        <div className="relative flex-1">
          <Search className="absolute left-2 top-2 w-4 h-4 text-gray-400" />
          <input value={searchTerm} onChange={(e) => setSearchTerm(e.target.value)}
            placeholder="Search by name or phone" className="w-full pl-8 pr-3 py-1.5 border rounded-md text-sm" />
        </div>
        <label className="flex items-center gap-2 border rounded px-3 text-sm">
          <Filter className="w-4 h-4" />
          <input type="checkbox" checked={showActiveOnly} onChange={(e) => setShowActiveOnly(e.target.checked)} /> Active only
        </label>
      </div>

      <div className="flex items-center gap-3 mb-3">
        <input type="checkbox" checked={isAllSelected}
          onChange={() => setSelectedDrivers(isAllSelected ? [] : filteredDrivers.map((d) => d.driverId))} />
        <span>Select All</span>
        {selectedDrivers.length > 0 && <span className="text-sm text-primary-700">{selectedDrivers.length} selected</span>}
      </div>

      {filteredDrivers.length === 0 ? <p className="py-8 text-center">No drivers found.</p> : (
        <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-3 xl:grid-cols-4 gap-2">
          {filteredDrivers.map((driver) => (
            <div key={driver.driverId} className="card p-4">
              <div className="flex justify-between">
                <div>
                  <h3 className="font-semibold">{driver.name}</h3>
                  <p className="text-sm text-gray-500">{driver.phone}</p>
                </div>
                <input type="checkbox" checked={selectedDrivers.includes(driver.driverId)}
                  onChange={() => setSelectedDrivers((prev) => prev.includes(driver.driverId)
                    ? prev.filter((id) => id !== driver.driverId) : [...prev, driver.driverId])} />
              </div>
              <p className="text-sm mt-2">Vehicle: {vehicles.find((v) => v.vehicleId === driver.assignedVehicleId)?.vehicleNumber || 'Unassigned'}</p>
              <p className={`text-sm ${driver.isActive ? 'text-green-700' : 'text-red-700'}`}>
                {driver.isActive ? 'Active' : 'Inactive'}
              </p>
              <div className="flex gap-2 mt-3">
                <button onClick={() => openEdit(driver)} className="flex-1 bg-blue-50 text-blue-700 rounded py-1 text-sm">Edit</button>
                <button onClick={() => handleDelete(driver.driverId)} className="flex-1 bg-red-50 text-red-700 rounded py-1 text-sm">Delete</button>
              </div>
            </div>
          ))}
        </div>
      )}

      {showModal && (
        <div className="fixed inset-0 bg-black bg-opacity-50 flex items-center justify-center z-50">
          <form onSubmit={handleSubmit} className="bg-white dark:bg-gray-800 rounded-lg p-6 w-full max-w-md space-y-3">
            <h2 className="text-xl font-bold">{modalMode === 'create' ? 'Add Driver' : 'Edit Driver'}</h2>
            <input name="name" value={form.name} onChange={handleChange} placeholder="Name" required className="w-full border rounded p-2" />
            <input name="phone" value={form.phone} onChange={handleChange} placeholder="Phone" required className="w-full border rounded p-2" />
            <select name="assignedVehicleId" value={form.assignedVehicleId ?? ''} onChange={handleChange} className="w-full border rounded p-2">
              <option value="">Unassigned</option>
              {vehicles.map((vehicle) => (
                <option key={vehicle.vehicleId} value={vehicle.vehicleId}>{vehicle.vehicleNumber}</option>
              ))}
            </select>
            <label className="flex items-center gap-2">
              <input name="isActive" type="checkbox" checked={form.isActive} onChange={handleChange} /> Active
            </label>
            {formError && <p className="text-red-600 text-sm">{formError}</p>}
            <div className="flex gap-2">
              <button type="submit" disabled={submitting} className="flex-1 btn-primary py-2 rounded">{submitting ? 'Saving…' : 'Save'}</button>
              <button type="button" onClick={() => setShowModal(false)} className="flex-1 bg-gray-300 rounded py-2">Cancel</button>
            </div>
          </form>
        </div>
      )}
    </div>
  );
}
