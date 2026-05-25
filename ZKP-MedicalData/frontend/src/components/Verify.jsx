import React, { useState } from 'react';
import api, { verify } from '../api';

const Verify = ({ protocol }) => {
    const [jsonInput, setJsonInput] = useState('');

    const [formData, setFormData] = useState({
        commitmentV: '',
        commitmentVPrime: '',
        proof: '',
        threshold: 0
    });

    const [groth16Data, setGroth16Data] = useState({
        proof: '',
        publicSignals: '',
        threshold: 0
    });
    const [result, setResult] = useState(null);
    const [error, setError] = useState(null);
    const [loading, setLoading] = useState(false);

    const handleJsonChange = (e) => {
        const json = e.target.value;
        setJsonInput(json);
        try {
            const parsed = JSON.parse(json);
            if (protocol === 'groth16') {

                if (parsed.proof && parsed.publicSignals) {
                    setGroth16Data({
                        proof: JSON.stringify(parsed.proof, null, 2),
                        publicSignals: JSON.stringify(parsed.publicSignals, null, 2),
                        threshold: parsed.threshold ?? 0
                    });
                    setError(null);
                }
            } else {

                if (parsed.commitmentV && parsed.commitmentVPrime && parsed.proof && parsed.threshold) {
                    setFormData({
                        commitmentV: parsed.commitmentV,
                        commitmentVPrime: parsed.commitmentVPrime,
                        proof: JSON.stringify(parsed.proof, null, 2),
                        threshold: parsed.threshold
                    });
                    setError(null);
                }
            }
        } catch (err) {

        }
    };

    const handleChange = (e) => {
        const { name, value } = e.target;
        setFormData(prev => ({
            ...prev,
            [name]: value
        }));
    };

    const handleVerify = async (e) => {
        e.preventDefault();
        setLoading(true);
        setError(null);
        setResult(null);

        try {
            let payload;

            if (protocol === 'groth16') {
                if (!groth16Data.proof) {
                    throw new Error("Proof JSON required. Paste the proof JSON at the top.");
                }
                let parsedProof, parsedSignals;
                try {
                    parsedProof = JSON.parse(groth16Data.proof);
                    parsedSignals = JSON.parse(groth16Data.publicSignals);
                } catch (e) {
                    throw new Error("Invalid Groth16 proof or public signals JSON.");
                }
                payload = {
                    proof: parsedProof,
                    publicSignals: parsedSignals,
                    threshold: parseInt(groth16Data.threshold)
                };
            } else {
                if (!formData.proof) {
                    throw new Error("Proof JSON required. Paste the proof JSON at the top.");
                }
                let parsedProof;
                try {
                    parsedProof = JSON.parse(formData.proof);
                } catch (e) {
                    throw new Error("Invalid Proof JSON from the pasted proof.");
                }
                payload = {
                    commitmentV: formData.commitmentV,
                    commitmentVPrime: formData.commitmentVPrime,
                    proof: parsedProof,
                    threshold: parseInt(formData.threshold)
                };
            }

            const response = await verify(protocol, payload);
            setResult(response.data);
        } catch (err) {
            setError(err.response?.data || err.message);
        } finally {
            setLoading(false);
        }
    };

    return (
        <div className="verify-page">
            <div className="verify-layout">
                <div className="card fade-in verify-form-card">
                <h2>Verify Proof</h2>
                <p className="subtitle">
                    Verify the validity of a zero-knowledge proof.
                    <span className="protocol-badge">{
                        protocol === 'groth16' ? 'Groth16'
                        : protocol === 'optimised' ? 'Pedersen ZKP (M1–M7)'
                        : 'Pedersen ZKP'
                    }</span>
                </p>

                <div className="json-import-section">
                    <label className="section-label">Paste Proof JSON here to auto-fill:</label>
                    <textarea
                        value={jsonInput}
                        onChange={handleJsonChange}
                        placeholder='Paste the JSON output from the "Prove" page here...'
                        className="code-textarea small-height"
                    />
                </div>

                <div className="divider"><span>OR Enter Manually</span></div>

                <form onSubmit={handleVerify}>
                    {protocol === 'groth16' ? (
                        <>
                            <div className="form-group">
                                <label>Proof JSON</label>
                                <textarea
                                    name="proof"
                                    value={groth16Data.proof}
                                    onChange={(e) => setGroth16Data(prev => ({ ...prev, proof: e.target.value }))}
                                    required
                                    className="code-textarea small-height"
                                    placeholder='{"pi_a":[...], "pi_b":[...], "pi_c":[...], ...}'
                                />
                            </div>
                            <div className="form-group">
                                <label>Public Signals JSON</label>
                                <textarea
                                    name="publicSignals"
                                    value={groth16Data.publicSignals}
                                    onChange={(e) => setGroth16Data(prev => ({ ...prev, publicSignals: e.target.value }))}
                                    required
                                    className="code-textarea small-height"
                                    placeholder='["1", "100"]'
                                />
                            </div>
                            <div className="form-group">
                                <label>Threshold</label>
                                <input
                                    type="number"
                                    name="threshold"
                                    value={groth16Data.threshold}
                                    onChange={(e) => {
                                        const newThreshold = e.target.value;
                                        setGroth16Data(prev => {

                                            let updatedSignals = prev.publicSignals;
                                            try {
                                                const signals = JSON.parse(prev.publicSignals);
                                                if (Array.isArray(signals) && signals.length >= 2) {
                                                    signals[1] = String(newThreshold);
                                                    updatedSignals = JSON.stringify(signals, null, 2);
                                                }
                                            } catch {

                                            }
                                            return { ...prev, threshold: newThreshold, publicSignals: updatedSignals };
                                        });
                                    }}
                                    required
                                    className="modern-input"
                                />
                            </div>
                        </>
                    ) : (
                        <>
                            <div className="form-row">
                                <div className="form-group">
                                    <label>Commitment V</label>
                                    <input
                                        type="text"
                                        name="commitmentV"
                                        value={formData.commitmentV}
                                        onChange={handleChange}
                                        required
                                        className="modern-input"
                                    />
                                </div>
                                <div className="form-group">
                                    <label>Commitment V'</label>
                                    <input
                                        type="text"
                                        name="commitmentVPrime"
                                        value={formData.commitmentVPrime}
                                        onChange={handleChange}
                                        required
                                        className="modern-input"
                                    />
                                </div>
                            </div>

                            <div className="form-group">
                                <label>Threshold</label>
                                <input
                                    type="number"
                                    name="threshold"
                                    value={formData.threshold}
                                    onChange={handleChange}
                                    required
                                    className="modern-input"
                                />
                            </div>
                        </>
                    )}

                    <button type="submit" disabled={loading} className="primary-btn">
                        {loading ? 'Verifying...' : 'Verify Proof'}
                    </button>
                </form>

                {error && <div className="error-message">
                    <strong>Error:</strong> {typeof error === 'object' ? JSON.stringify(error) : error}
                </div>}
                </div>

                <div className={`verify-result-panel ${result ? 'slide-in-right' : 'verify-placeholder'}`}>
                    {result ? (
                        <div className={`result-card ${result.isValid ? 'success' : 'failure'}`}>
                            <div className="result-icon">
                                {result.isValid ? (
                                    <svg xmlns="http://www.w3.org/2000/svg" width="64" height="64" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round">
                                        <path d="M22 11.08V12a10 10 0 1 1-5.93-9.14"></path>
                                        <polyline points="22 4 12 14.01 9 11.01"></polyline>
                                    </svg>
                                ) : (
                                    <svg xmlns="http://www.w3.org/2000/svg" width="64" height="64" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round">
                                        <circle cx="12" cy="12" r="10"></circle>
                                        <line x1="15" y1="9" x2="9" y2="15"></line>
                                        <line x1="9" y1="9" x2="15" y2="15"></line>
                                    </svg>
                                )}
                            </div>
                            <h3>{result.isValid ? 'Proof Valid' : 'Proof Invalid'}</h3>
                            <p>{result.message}</p>
                            <div className="result-details">
                                <span className="detail-label">Threshold:</span>
                                <span className="detail-value">{result.threshold}</span>
                            </div>
                        </div>
                    ) : (
                        <div className="placeholder-card">
                            <p>Result will appear here after verification.</p>
                        </div>
                    )}
                </div>
            </div>
        </div>
    );
};

export default Verify;
