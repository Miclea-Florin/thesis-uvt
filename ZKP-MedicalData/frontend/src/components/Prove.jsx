import React, { useState } from 'react';
import api, { prove } from '../api';

const Prove = ({ protocol }) => {
    const [value, setValue] = useState(0);
    const [threshold, setThreshold] = useState(0);
    const [result, setResult] = useState(null);
    const [error, setError] = useState(null);
    const [loading, setLoading] = useState(false);
    const [copySuccess, setCopySuccess] = useState('');

    const [pdfFile, setPdfFile] = useState(null);
    const [pdfLoading, setPdfLoading] = useState(false);
    const [bloodWorkData, setBloodWorkData] = useState(null);
    const [selectedTest, setSelectedTest] = useState('');

    const [fhirFile, setFhirFile] = useState(null);
    const [fhirLoading, setFhirLoading] = useState(false);
    const [dataSource, setDataSource] = useState('none');

    const handlePdfUpload = async (e) => {
        const file = e.target.files[0];
        if (!file) return;

        setPdfFile(file);
        setFhirFile(null);
        setPdfLoading(true);
        setError(null);
        setBloodWorkData(null);
        setSelectedTest('');
        setDataSource('pdf');

        try {
            const formData = new FormData();
            formData.append('file', file);

            const response = await api.post('/api/pdf/parse/bloodwork', formData, {
                headers: {
                    'Content-Type': 'multipart/form-data',
                },
            });

            if (response.data.success) {
                setBloodWorkData(response.data.bloodWorkResults);
            } else {
                setError('Failed to parse PDF');
            }
        } catch (err) {
            setError(err.response?.data || err.message);
        } finally {
            setPdfLoading(false);
        }
    };

    const handleFhirUpload = async (e) => {
        const file = e.target.files[0];
        if (!file) return;

        setFhirFile(file);
        setPdfFile(null);
        setFhirLoading(true);
        setError(null);
        setBloodWorkData(null);
        setSelectedTest('');
        setDataSource('fhir');

        try {
            const formData = new FormData();
            formData.append('file', file);

            const response = await api.post('/api/fhir/parse/bloodwork', formData, {
                headers: {
                    'Content-Type': 'multipart/form-data',
                },
            });

            if (response.data.success) {
                setBloodWorkData(response.data.bloodWorkResults);
            } else {
                setError('Failed to parse FHIR Bundle');
            }
        } catch (err) {
            setError(err.response?.data || err.message);
        } finally {
            setFhirLoading(false);
        }
    };

    const handleTestSelect = (e) => {
        const testKey = e.target.value;
        setSelectedTest(testKey);
        if (testKey && bloodWorkData && bloodWorkData[testKey]) {
            const rawValue = parseFloat(bloodWorkData[testKey]);

            const isDecimal = rawValue % 1 !== 0;
            const zkpValue = isDecimal ? Math.round(rawValue * 10) : Math.round(rawValue);
            setValue(zkpValue);
        }
    };

    const handleProve = async (e) => {
        e.preventDefault();
        setLoading(true);
        setError(null);
        setResult(null);
        setCopySuccess('');

        try {
            const response = await prove(protocol, value, threshold);
            setResult(JSON.stringify(response.data, null, 2));
        } catch (err) {
            setError(err.response?.data || err.message);
        } finally {
            setLoading(false);
        }
    };

    const copyToClipboard = async () => {
        try {
            await navigator.clipboard.writeText(result);
            setCopySuccess('Copied!');
            setTimeout(() => setCopySuccess(''), 2000);
        } catch (err) {
            setCopySuccess('Failed to copy');
        }
    };

    return (
        <div className="page-centered">
            <div className="card fade-in">
            <h2>Generate Zero-Knowledge Proof</h2>
            <p className="subtitle">
                Prove that a value is within a range without revealing it.
                <span className="protocol-badge">{
                    protocol === 'groth16' ? 'Groth16'
                    : protocol === 'optimised' ? 'Pedersen ZKP (M1–M7)'
                    : 'Pedersen ZKP'
                }</span>
            </p>

            {}
            <div className="pdf-upload-section" style={{ marginBottom: '24px', padding: '16px', backgroundColor: 'var(--secondary-bg)', borderRadius: '8px', border: '1px solid var(--border-color)' }}>
                <h3 style={{ marginBottom: '12px', color: 'var(--text-main)' }}>📋 Upload Medical Data</h3>
                <p style={{ fontSize: '14px', color: 'var(--text-secondary)', marginBottom: '12px' }}>
                    Upload a medical PDF or a FHIR R4 Bundle JSON to automatically extract blood work values.
                </p>

                <div style={{ display: 'flex', gap: '16px', flexWrap: 'wrap' }}>
                    {}
                    <div style={{ flex: '1', minWidth: '200px' }}>
                        <label style={{ display: 'block', marginBottom: '6px', fontWeight: 'bold', fontSize: '13px', color: 'var(--text-main)' }}>
                            Medical PDF
                        </label>
                        <input
                            type="file"
                            accept=".pdf"
                            onChange={handlePdfUpload}
                            className="modern-input"
                            style={{ width: '100%' }}
                        />
                        {pdfLoading && <p style={{ color: 'var(--primary-color)', fontSize: '13px', marginTop: '4px' }}>Parsing PDF...</p>}
                    </div>

                    {}
                    <div style={{ flex: '1', minWidth: '200px' }}>
                        <label style={{ display: 'block', marginBottom: '6px', fontWeight: 'bold', fontSize: '13px', color: 'var(--text-main)' }}>
                            FHIR R4 Bundle (JSON)
                        </label>
                        <input
                            type="file"
                            accept=".json"
                            onChange={handleFhirUpload}
                            className="modern-input"
                            style={{ width: '100%' }}
                        />
                        {fhirLoading && <p style={{ color: 'var(--primary-color)', fontSize: '13px', marginTop: '4px' }}>Parsing FHIR Bundle...</p>}
                    </div>
                </div>

                {dataSource !== 'none' && bloodWorkData && (
                    <p style={{ fontSize: '12px', color: 'var(--primary-color)', marginTop: '8px', fontWeight: 'bold' }}>
                        ✓ Data loaded via {dataSource === 'fhir' ? 'FHIR R4 Bundle' : 'PDF'}
                    </p>
                )}

                {bloodWorkData && (
                    <div style={{ marginTop: '16px' }}>
                        <label style={{ display: 'block', marginBottom: '8px', fontWeight: 'bold', color: 'var(--text-main)' }}>
                            Select a test to prove:
                        </label>
                        <select
                            value={selectedTest}
                            onChange={handleTestSelect}
                            className="modern-input"
                            style={{ width: '100%', padding: '8px' }}
                        >
                            <option value="">-- Select a blood test --</option>
                            {Object.entries(bloodWorkData).map(([key, val]) => (
                                <option key={key} value={key}>
                                    {key}: {val}
                                </option>
                            ))}
                        </select>
                        <p style={{ fontSize: '12px', color: 'var(--text-secondary)', marginTop: '8px' }}>
                            Note: Decimal values are multiplied by 10 for ZKP compatibility (e.g., 5.4 → 54). Integer values remain unchanged.
                        </p>

                        {}
                        <details style={{ marginTop: '12px' }}>
                            <summary style={{ cursor: 'pointer', color: 'var(--primary-color)' }}>View all extracted data</summary>
                            <pre style={{
                                backgroundColor: 'var(--card-bg)',
                                padding: '12px',
                                borderRadius: '4px',
                                fontSize: '12px',
                                overflow: 'auto',
                                maxHeight: '200px',
                                color: 'var(--text-main)',
                                border: '1px solid var(--border-color)'
                            }}>
                                {JSON.stringify(bloodWorkData, null, 2)}
                            </pre>
                        </details>
                    </div>
                )}
            </div>

            <div className="divider" style={{ margin: '24px 0', textAlign: 'center', color: 'var(--text-secondary)' }}>
                <span>OR enter values manually</span>
            </div>

            <form onSubmit={handleProve}>
                <div className="form-row">
                    <div className="form-group">
                        <label>Value (Private)</label>
                        <input
                            type="number"
                            value={value}
                            onChange={(e) => setValue(e.target.value)}
                            required
                            className="modern-input"
                            placeholder="Enter secret value"
                        />
                    </div>
                    <div className="form-group">
                        <label>Threshold (Public)</label>
                        <input
                            type="number"
                            value={threshold}
                            onChange={(e) => setThreshold(e.target.value)}
                            required
                            className="modern-input"
                            placeholder="Enter threshold"
                        />
                    </div>
                </div>
                <button type="submit" disabled={loading} className="primary-btn">
                    {loading ? 'Generating Proof...' : 'Generate Proof'}
                </button>
            </form>

            {error && <div className="error-message">
                <strong>Error:</strong> {typeof error === 'object' ? JSON.stringify(error) : error}
            </div>}

            {result && (
                <div className="result-section slide-up">
                    <div className="result-header">
                        <h3>Proof Generated</h3>
                        <button onClick={copyToClipboard} className="secondary-btn small-btn">
                            {copySuccess || 'Copy JSON'}
                        </button>
                    </div>
                    <textarea
                        readOnly
                        value={result}
                        className="code-textarea"
                        rows={10}
                    />
                    <p className="hint">Copy this JSON and paste it in the Verify page.</p>
                </div>
            )}
            </div>
        </div>
    );
};

export default Prove;
