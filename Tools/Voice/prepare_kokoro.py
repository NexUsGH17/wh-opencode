def optimise(model, output):
    # Older CPU kernels for ConvInteger with a dilated 1D filter can be slower
    # than plain float. Unpack only the convolution weights, leaving LSTMs intact.
    import onnx
    from onnx import numpy_helper as nh
    m=onnx.load(str(model))
    nodes=m.graph.node
    tensors={q.name:q for q in m.graph.initializer}
    src={x:n for n in nodes for x in n.output}
    users={}
    for n in nodes:
        for k in n.input: users.setdefault(k,[]).append(n)
    done=0
    for n in list(nodes):
        if n.op_type!='ConvInteger': continue
        a,w,az,wz=n.input
        q=src[a]
        cast,=users[n.output[0]]
        mul,=users[cast.output[0]]
        assert q.op_type=='DynamicQuantizeLinear' and q.output[2]==az
        assert cast.op_type=='Cast' and mul.op_type=='Mul'
        scales=src[next(i for i in mul.input if i!=cast.output[0])]
        assert scales.op_type=='Mul' and q.output[1] in scales.input
        scale=next(i for i in scales.input if i!=q.output[1])
        def get(t):return nh.to_array(tensors[t]).astype('float32')
        val=(get(w)-get(wz))*get(scale)
        name=w+'__fp'
        if name not in tensors:
            tensors[name]=nh.from_array(val,name)
            m.graph.initializer.append(tensors[name])
        n.op_type='Conv'
        del n.input[:]
        n.input.extend([q.input[0],name])
        n.output[0]=mul.output[0]
        nodes.remove(cast)
        nodes.remove(mul)
        done+=1
    assert done==88
    needed=set(t.name for t in m.graph.output)
    for n in reversed(list(nodes)):
        if n.op_type in ('DynamicQuantizeLinear','Mul') and not needed.intersection(n.output):
            nodes.remove(n)
        else:
            needed.update(n.input)
    for t in list(m.graph.initializer):
        if t.name not in needed and t.name.endswith(('_scale','_zero_point','_quantized')):
            m.graph.initializer.remove(t)
    # This export has implicit references in a loop body. Order their producers first.
    from graphlib import TopologicalSorter
    origin={x:i for i,n in enumerate(nodes) for x in n.output}
    def dependencies(n):
        yield from n.input
        for attr in n.attribute:
            if attr.HasField('g'):
                for child in attr.g.node: yield from dependencies(child)
    order=TopologicalSorter({i:{origin[x] for x in dependencies(n) if x in origin} for i,n in enumerate(nodes)})
    sorted_nodes=[nodes[i] for i in order.static_order()]
    del nodes[:]
    nodes.extend(sorted_nodes)
    onnx.checker.check_model(m)
    onnx.save(m,str(output))
if __name__=='__main__':
    import sys
    optimise(*sys.argv[1:])
