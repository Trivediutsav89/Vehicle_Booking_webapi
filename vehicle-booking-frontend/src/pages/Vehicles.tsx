import { useEffect, useState } from 'react';
import type { ChangeEvent, FormEvent } from 'react';
import { Plus, Search, Filter, CheckCircle, XCircle } from 'lucide-react';
import { getErrorMessage, vehicleApi } from '../services/api';
import type { Vehicle } from '../types';

type VehicleForm = Omit<Vehicle, 'vehicleId' | 'bookings' | 'driver'>;

const emptyForm: VehicleForm = {
  vehicleNumber: '', type: 'Sedan', model: '', capacity: 4,
  ratePerKM: 0, isAvailable: true, imageUrl: '',
};

export default function Vehicles() {
  const [vehicles, setVehicles] = useState<Vehicle[]>([]);
  const [loading, setLoading] = useState(true);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [searchTerm, setSearchTerm] = useState('');
  const [selectedType, setSelectedType] = useState('');
  const [showModal, setShowModal] = useState(false);
  const [modalMode, setModalMode] = useState<'create' | 'edit'>('create');
  const [form, setForm] = useState<VehicleForm>(emptyForm);
  const [editId, setEditId] = useState<number | null>(null);
  const [formError, setFormError] = useState<string | null>(null);
  const [submitting, setSubmitting] = useState(false);
  const [selectedVehicles, setSelectedVehicles] = useState<number[]>([]);
  const [showBulkModal, setShowBulkModal] = useState(false);
  const [bulkAvailable, setBulkAvailable] = useState(true);

  useEffect(() => {
    vehicleApi.getAll().then((res) => {
      setVehicles(res.data);
      setLoadError(null);
    }).catch((error: unknown) => setLoadError(getErrorMessage(error, 'Failed to load vehicles')))
      .finally(() => setLoading(false));
  }, []);

  const filteredVehicles = vehicles.filter((v) =>
    (v.model.toLowerCase().includes(searchTerm.toLowerCase()) ||
      v.vehicleNumber.toLowerCase().includes(searchTerm.toLowerCase())) &&
    (!selectedType || v.type === selectedType));

  const isAllSelected = filteredVehicles.length > 0 &&
    filteredVehicles.every((v) => selectedVehicles.includes(v.vehicleId));

  const openCreate = () => {
    setForm(emptyForm);
    setModalMode('create');
    setEditId(null);
    setFormError(null);
    setShowModal(true);
  };

  const openEdit = (vehicle: Vehicle) => {
    setForm({
      vehicleNumber: vehicle.vehicleNumber, type: vehicle.type, model: vehicle.model,
      capacity: vehicle.capacity, ratePerKM: vehicle.ratePerKM,
      isAvailable: vehicle.isAvailable, imageUrl: vehicle.imageUrl ?? '',
    });
    setModalMode('edit');
    setEditId(vehicle.vehicleId);
    setFormError(null);
    setShowModal(true);
  };

  const handleChange = (event: ChangeEvent<HTMLInputElement | HTMLSelectElement>) => {
    const target = event.target;
    const { name, value } = target;
    const nextValue = target instanceof HTMLInputElement && target.type === 'checkbox'
      ? target.checked
      : target instanceof HTMLInputElement && target.type === 'number'
        ? Number(value)
        : value;
    setForm((previous) => ({ ...previous, [name]: nextValue }));
  };

  const handleSubmit = async (event: FormEvent) => {
    event.preventDefault();
    setSubmitting(true);
    setFormError(null);
    try {
      if (modalMode === 'create') {
        const res = await vehicleApi.create(form);
        setVehicles((previous) => [...previous, res.data]);
      } else if (editId !== null) {
        const res = await vehicleApi.update(editId, { ...form, vehicleId: editId });
        setVehicles((previous) => previous.map((v) => v.vehicleId === editId ? res.data : v));
      }
      setShowModal(false);
    } catch (error: unknown) {
      setFormError(getErrorMessage(error, 'Error saving vehicle'));
    } finally {
      setSubmitting(false);
    }
  };

  const handleDelete = async (id: number) => {
    if (!window.confirm('Delete this vehicle?')) return;
    try {
      await vehicleApi.delete(id);
      setVehicles((previous) => previous.filter((v) => v.vehicleId !== id));
    } catch (error: unknown) {
      window.alert(getErrorMessage(error, 'Failed to delete vehicle'));
    }
  };

  const toggleSelectAll = () => setSelectedVehicles(isAllSelected ? [] : filteredVehicles.map((v) => v.vehicleId));

  const handleBulkDelete = async () => {
    if (!window.confirm(`Delete ${selectedVehicles.length} selected vehicles?`)) return;
    try {
      await Promise.all(selectedVehicles.map((id) => vehicleApi.delete(id)));
      setVehicles((previous) => previous.filter((v) => !selectedVehicles.includes(v.vehicleId)));
      setSelectedVehicles([]);
    } catch (error: unknown) {
      window.alert(getErrorMessage(error, 'Failed to delete some vehicles'));
    }
  };

  const handleBulkUpdate = async (event: FormEvent) => {
    event.preventDefault();
    try {
      const updates = selectedVehicles.map((id) => {
        const vehicle = vehicles.find((v) => v.vehicleId === id);
        if (!vehicle) return Promise.resolve(null);
        return vehicleApi.update(id, { ...vehicle, isAvailable: bulkAvailable });
      });
      await Promise.all(updates);
      setVehicles((previous) => previous.map((v) =>
        selectedVehicles.includes(v.vehicleId) ? { ...v, isAvailable: bulkAvailable } : v));
      setSelectedVehicles([]);
      setShowBulkModal(false);
    } catch (error: unknown) {
      window.alert(getErrorMessage(error, 'Failed to update some vehicles'));
    }
  };

  if (loading) return <div className="p-8 text-center">Loading vehicles…</div>;
  if (loadError) return <div className="p-8 text-center text-red-600">{loadError}</div>;

  return (
    <div className="bg-gray-50 dark:bg-gray-900 p-4">
      <div className="flex justify-between items-center mb-4">
        <h1 className="text-2xl font-bold">Vehicle Management</h1>
        <button onClick={openCreate} className="btn-primary flex items-center gap-2">
          <Plus className="w-4 h-4" /> Add Vehicle
        </button>
      </div>

      <div className="flex gap-2 mb-4">
        <div className="relative flex-1">
          <Search className="absolute left-2 top-2 w-4 h-4 text-gray-400" />
          <input value={searchTerm} onChange={(e) => setSearchTerm(e.target.value)}
            placeholder="Search by model or number"
            className="w-full pl-8 pr-3 py-1.5 border rounded-md text-sm" />
        </div>
        <div className="relative">
          <Filter className="absolute left-2 top-2 w-4 h-4 text-gray-400" />
          <select value={selectedType} onChange={(e) => setSelectedType(e.target.value)}
            className="pl-8 pr-3 py-1.5 border rounded-md text-sm">
            <option value="">All Types</option>
            <option>Sedan</option><option>SUV</option><option>Hatchback</option><option>Truck</option><option>Van</option>
          </select>
        </div>
      </div>

      <div className="grid grid-cols-2 md:grid-cols-4 gap-2 mb-4">
        <div className="card">Total: {vehicles.length}</div>
        <div className="card">Available: {vehicles.filter((v) => v.isAvailable).length}</div>
        <div className="card">In use: {vehicles.filter((v) => !v.isAvailable).length}</div>
        <div className="card">Types: {new Set(vehicles.map((v) => v.type)).size}</div>
      </div>

      <div className="flex items-center gap-3 mb-3">
        <input type="checkbox" checked={isAllSelected} onChange={toggleSelectAll} id="selectAllVehicles" />
        <label htmlFor="selectAllVehicles">Select All</label>
        {selectedVehicles.length > 0 && (
          <>
            <span className="text-sm text-primary-700">{selectedVehicles.length} selected</span>
            <button onClick={handleBulkDelete} className="text-sm text-red-600">Bulk delete</button>
            <button onClick={() => setShowBulkModal(true)} className="text-sm text-blue-600">Set availability</button>
          </>
        )}
      </div>

      {filteredVehicles.length === 0 ? (
        <p className="text-center py-8">No vehicles found.</p>
      ) : (
        <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-3 xl:grid-cols-4 gap-2">
          {filteredVehicles.map((vehicle) => (
            <div key={vehicle.vehicleId} className="card p-4">
              <div className="flex justify-between items-start">
                <div>
                  <h3 className="font-semibold">{vehicle.model}</h3>
                  <p className="text-sm text-gray-500">{vehicle.vehicleNumber} · {vehicle.type}</p>
                </div>
                <input type="checkbox" checked={selectedVehicles.includes(vehicle.vehicleId)}
                  onChange={() => setSelectedVehicles((prev) => prev.includes(vehicle.vehicleId)
                    ? prev.filter((id) => id !== vehicle.vehicleId) : [...prev, vehicle.vehicleId])} />
              </div>
              {vehicle.imageUrl && <img src={vehicle.imageUrl} alt={vehicle.model} className="w-full h-32 object-cover my-2" />}
              <div className="text-sm space-y-1">
                <p>Capacity: {vehicle.capacity}</p>
                <p>Rate/km: ₹{vehicle.ratePerKM}</p>
                <p className={vehicle.isAvailable ? 'text-green-700' : 'text-red-700'}>
                  {vehicle.isAvailable ? <CheckCircle className="inline w-4 h-4" /> : <XCircle className="inline w-4 h-4" />}
                  {' '}{vehicle.isAvailable ? 'Available' : 'In use'}
                </p>
              </div>
              <div className="flex gap-2 mt-3">
                <button onClick={() => openEdit(vehicle)} className="flex-1 bg-blue-50 text-blue-700 rounded py-1 text-sm">Edit</button>
                <button onClick={() => handleDelete(vehicle.vehicleId)} className="flex-1 bg-red-50 text-red-700 rounded py-1 text-sm">Delete</button>
              </div>
            </div>
          ))}
        </div>
      )}

      {showModal && (
        <div className="fixed inset-0 bg-black bg-opacity-50 flex items-center justify-center z-50">
          <form onSubmit={handleSubmit} className="bg-white dark:bg-gray-800 rounded-lg p-6 w-full max-w-md space-y-3">
            <h2 className="text-xl font-bold">{modalMode === 'create' ? 'Add Vehicle' : 'Edit Vehicle'}</h2>
            <input name="vehicleNumber" value={form.vehicleNumber} onChange={handleChange} placeholder="Vehicle number" required className="w-full border rounded p-2" />
            <input name="model" value={form.model} onChange={handleChange} placeholder="Model" required className="w-full border rounded p-2" />
            <select name="type" value={form.type} onChange={handleChange} className="w-full border rounded p-2">
              <option>Sedan</option><option>SUV</option><option>Hatchback</option><option>Truck</option><option>Van</option>
            </select>
            <input name="capacity" type="number" min="1" max="100" value={form.capacity} onChange={handleChange} className="w-full border rounded p-2" />
            <input name="ratePerKM" type="number" min="0" step="0.01" value={form.ratePerKM} onChange={handleChange} className="w-full border rounded p-2" />
            <input name="imageUrl" value={form.imageUrl} onChange={handleChange} placeholder="Image URL (optional)" className="w-full border rounded p-2" />
            <label className="flex items-center gap-2">
              <input name="isAvailable" type="checkbox" checked={form.isAvailable} onChange={handleChange} /> Available
            </label>
            {formError && <p className="text-red-600 text-sm">{formError}</p>}
            <div className="flex gap-2">
              <button type="submit" disabled={submitting} className="flex-1 btn-primary py-2 rounded">{submitting ? 'Saving…' : 'Save'}</button>
              <button type="button" onClick={() => setShowModal(false)} className="flex-1 bg-gray-300 rounded py-2">Cancel</button>
            </div>
          </form>
        </div>
      )}

      {showBulkModal && (
        <div className="fixed inset-0 bg-black bg-opacity-50 flex items-center justify-center z-50">
          <form onSubmit={handleBulkUpdate} className="bg-white rounded-lg p-6 space-y-3">
            <h2 className="font-bold">Set availability for {selectedVehicles.length} vehicles</h2>
            <label className="flex items-center gap-2">
              <input type="checkbox" checked={bulkAvailable} onChange={(e) => setBulkAvailable(e.target.checked)} /> Available
            </label>
            <div className="flex gap-2">
              <button type="submit" className="btn-primary px-4 py-2 rounded">Apply</button>
              <button type="button" onClick={() => setShowBulkModal(false)} className="bg-gray-300 px-4 py-2 rounded">Cancel</button>
            </div>
          </form>
        </div>
      )}
    </div>
  );
}
